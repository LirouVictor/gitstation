using GitStation.Core.Diff;

namespace GitStation.Core.Operacoes.Patch;

/// <summary>Onde o patch entra: só na pasta (<c>git apply</c>), na pasta e no staging (<c>--index</c>) ou só no staging (<c>--cached</c>).</summary>
public enum DestinoDoPatch { PastaDeTrabalho, PastaEStaging, SoStaging }

/// <summary>Como o arquivo entra: direto, pelo merge em 3 vias sem conflito, em 3 vias com conflito, ou não entra.</summary>
public enum EncaixeDoArquivo { Encaixa, TresVias, Conflito, NaoEncaixa }

/// <summary>O patch inteiro: direto, só em 3 vias (pode parar em conflito) ou não aplica.</summary>
public enum ModoDoPatch { Direto, TresVias, NaoEncaixa }

/// <summary>Um arquivo do patch, com as contagens do <c>git apply --numstat</c> (nulas no binário).</summary>
public sealed record ArquivoDoPatch(string Caminho, string? Antigo, int? Adicoes, int? Remocoes, EncaixeDoArquivo Encaixe)
{
    public bool Novo { get; init; }

    public bool Excluido { get; init; }

    public bool Binario { get; init; }

    /// <summary>Já tem alteração na pasta ou no staging: o patch mexe por cima dela.</summary>
    public bool AlteradoLocalmente { get; init; }

    /// <summary>Trechos (<see cref="TextoDoPatch.Secoes"/>) deste arquivo, na ordem; vazio se o patch não separa por arquivo.</summary>
    public IReadOnlyList<int> Secoes { get; init; } = [];

    public string Nome => Caminho[(Caminho.LastIndexOf('/') + 1)..];

    public string Pasta => Caminho.Contains('/') ? Caminho[..Caminho.LastIndexOf('/')] : "";
}

/// <param name="Head">HEAD na prévia; vazio num repositório sem commits.</param>
/// <param name="Estado">Status dos arquivos do patch na prévia: a aplicação recusa se mudou.</param>
/// <param name="Impedimento">Por que não dá para aplicar mesmo que o patch encaixe (operação em andamento, staging no am).</param>
/// <param name="Detalhe">O que o git disse ao recusar.</param>
public sealed record PreviaDoPatch(IReadOnlyList<ArquivoDoPatch> Arquivos, ModoDoPatch Modo, DestinoDoPatch Destino, CommitDoPatch? Commit,
    string Head, string Estado, string? Impedimento = null, string? Detalhe = null)
{
    /// <summary>Cria os commits com <c>git am</c> em vez de só aplicar as alterações.</summary>
    public bool ComoCommit => Commit is not null;

    public bool PodeAplicar => Impedimento is null && Modo != ModoDoPatch.NaoEncaixa && Arquivos.Count > 0;

    public IReadOnlyList<string> Caminhos => [.. Arquivos.SelectMany(a => a.Antigo is { } antigo ? new[] { antigo, a.Caminho } : [a.Caminho]).Distinct(StringComparer.Ordinal)];
}

/// <summary>Antes e depois de um arquivo do patch, para o diff. <c>SoTrechos</c>: o patch não encaixa e só os trechos dele aparecem.</summary>
public sealed record ConteudoDoArquivoDoPatch(byte[]? Antes, byte[]? Depois, bool SoTrechos);

/// <summary>Lê o patch sem mexer no repositório: arquivos, contagens e se encaixa (<c>git apply --check</c>, também em 3 vias).</summary>
public sealed partial class LeitorDePatch(IGit git, ConsultasGit consultas)
{
    public async Task<Resultado<PreviaDoPatch>> AnalisarAsync(string repo, byte[] patch, DestinoDoPatch destino, bool comoCommit,
        CancellationToken cancelar = default)
    {
        using var arquivo = ArquivoTemporario.Com(patch);
        var numstat = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("apply").Opcao("--numstat").Opcao("-z").Argumento(arquivo.Caminho), cancelar);
        if (!numstat.Sucesso) return Resultado.Falha<PreviaDoPatch>(Mensagens.Ler("PatchInvalido"), numstat.TextoErro.Trim());
        var arquivos = Agrupar(TextoDoPatch.LerNumstat(numstat.Texto), TextoDoPatch.Secoes(patch));
        if (arquivos.Count == 0) return Resultado.Falha<PreviaDoPatch>(Mensagens.Ler("PatchVazio"));

        var commit = comoCommit ? TextoDoPatch.LerCommit(patch) : null;
        if (comoCommit && commit is null) return Resultado.Falha<PreviaDoPatch>(Mensagens.Ler("PatchSemCommit"));
        var caminhos = arquivos.SelectMany(a => a.Antigo is { } antigo ? new[] { antigo, a.Caminho } : [a.Caminho]).Distinct().ToList();
        var (head, estado) = await EstadoAsync(repo, caminhos, cancelar);
        var alterados = ArquivoAlterado.LerStatus(estado).SelectMany(a => new[] { a.Caminho, a.Antigo }).OfType<string>().ToHashSet(StringComparer.Ordinal);
        arquivos = [.. arquivos.Select(a => a with { AlteradoLocalmente = alterados.Contains(a.Caminho) || (a.Antigo is { } x && alterados.Contains(x)) })];

        var (modo, encaixes, detalhe) = await ChecarAsync(repo, arquivo.Caminho, Opcoes(destino, comoCommit), destino != DestinoDoPatch.SoStaging || comoCommit,
            arquivos.Select(a => a.Caminho).ToList(), cancelar);
        arquivos = [.. arquivos.Select(a => a with { Encaixe = encaixes.GetValueOrDefault(a.Caminho, a.Encaixe) })];
        return Resultado.Ok(new PreviaDoPatch(arquivos, modo, destino, commit, head, estado, await ImpedimentoAsync(repo, comoCommit, cancelar), detalhe));
    }

    /// <summary>HEAD e status dos caminhos do patch: o que a aplicação revalida.</summary>
    public async Task<(string Head, string Estado)> EstadoAsync(string repo, IReadOnlyList<string> caminhos, CancellationToken cancelar = default)
    {
        var head = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("-q").Argumento("HEAD"), cancelar)).PrimeiraLinha().Trim();
        var status = await git.ExecutarBrutoAsync(Git.Em(repo).Opcao("--literal-pathspecs").Comando("status").Opcao("--porcelain=v1").Opcao("-z")
            .Opcao("--untracked-files=all").Caminhos(caminhos), cancelar);
        return (head, status.Texto);
    }

    internal static IReadOnlyList<string> Opcoes(DestinoDoPatch destino, bool comoCommit) =>
        comoCommit || destino == DestinoDoPatch.PastaEStaging ? ["--index"] : destino == DestinoDoPatch.SoStaging ? ["--cached"] : [];

    async Task<string?> ImpedimentoAsync(string repo, bool comoCommit, CancellationToken cancelar)
    {
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return Mensagens.Formatar("PatchOperacaoEmAndamento", andamento);
        if (await consultas.TemConflitoAsync(repo, cancelar)) return Mensagens.Ler("PatchConflitosPendentes");
        return comoCommit && !await consultas.IndiceVazioAsync(repo, cancelar) ? Mensagens.Ler("PatchAmComStaging") : null;
    }

    async Task<(ModoDoPatch, Dictionary<string, EncaixeDoArquivo>, string?)> ChecarAsync(string repo, string arquivo, IReadOnlyList<string> opcoes,
        bool tresViasPossivel, IReadOnlyList<string> caminhos, CancellationToken cancelar)
    {
        var direto = await git.ExecutarBrutoAsync(Aplicar(repo, arquivo, opcoes).Opcao("--check"), cancelar);
        if (direto.Sucesso) return (ModoDoPatch.Direto, [], null);
        var recusados = TextoDoPatch.Recusados(direto.TextoErro, caminhos);
        if (tresViasPossivel)
        {
            var tres = await git.ExecutarBrutoAsync(Aplicar(repo, arquivo, opcoes).Opcao("--3way").Opcao("--check"), cancelar);
            if (tres.Sucesso)
            {
                var (conflitos, limpos) = (TextoDoPatch.ComConflito(tres.TextoErro), TextoDoPatch.EmTresVias(tres.TextoErro));
                return (ModoDoPatch.TresVias, caminhos.ToDictionary(c => c, c => conflitos.Contains(c) ? EncaixeDoArquivo.Conflito
                    : limpos.Contains(c) || recusados.Contains(c) ? EncaixeDoArquivo.TresVias : EncaixeDoArquivo.Encaixa), null);
            }
            recusados = recusados.Union(TextoDoPatch.Recusados(tres.TextoErro, caminhos)).ToHashSet(StringComparer.Ordinal);
        }
        // Sem nome reconhecido na recusa (erro geral do git), nenhum arquivo é dado como certo.
        return (ModoDoPatch.NaoEncaixa, caminhos.ToDictionary(c => c, c => recusados.Count == 0 || recusados.Contains(c)
            ? EncaixeDoArquivo.NaoEncaixa : EncaixeDoArquivo.Encaixa), Detalhe(direto.TextoErro));
    }

    internal static GitArgs Aplicar(string repo, string arquivo, IEnumerable<string> opcoes)
    {
        var args = Git.Em(repo).Comando("apply");
        foreach (var opcao in opcoes) args = args.Opcao(opcao);
        return args.Argumento(arquivo);
    }

    static string Detalhe(string erro) => string.Join(Environment.NewLine, erro.Replace("\r", "", StringComparison.Ordinal).Split('\n')
        .Where(l => l.StartsWith("error: ", StringComparison.Ordinal) && !l.StartsWith("error: patch failed: ", StringComparison.Ordinal))
        .Select(l => l["error: ".Length..]).Distinct().Take(8));

    // O mbox com vários commits pode trazer o mesmo arquivo mais de uma vez: uma linha por arquivo, com as contagens somadas.
    static List<ArquivoDoPatch> Agrupar(IReadOnlyList<(string Caminho, string? Antigo, int? Adicoes, int? Remocoes)> entradas, IReadOnlyList<byte[]> secoes)
    {
        var alinhado = secoes.Count == entradas.Count;
        var porCaminho = new Dictionary<string, ArquivoDoPatch>(StringComparer.Ordinal);
        var ordem = new List<string>();
        for (var i = 0; i < entradas.Count; i++)
        {
            var (caminho, antigo, adicoes, remocoes) = entradas[i];
            var (novo, excluido, binario) = alinhado ? TextoDoPatch.Tipo(secoes[i]) : (false, false, adicoes is null);
            if (!porCaminho.TryGetValue(caminho, out var atual))
            {
                ordem.Add(caminho);
                porCaminho[caminho] = new(caminho, antigo, adicoes, remocoes, EncaixeDoArquivo.Encaixa)
                {
                    Novo = novo, Excluido = excluido, Binario = binario || adicoes is null, Secoes = alinhado ? [i] : [],
                };
                continue;
            }
            porCaminho[caminho] = atual with
            {
                Adicoes = atual.Adicoes + adicoes, Remocoes = atual.Remocoes + remocoes, Excluido = excluido, Binario = atual.Binario || binario,
                Secoes = alinhado ? [.. atual.Secoes, i] : [],
            };
        }
        return [.. ordem.Select(c => porCaminho[c])];
    }
}
