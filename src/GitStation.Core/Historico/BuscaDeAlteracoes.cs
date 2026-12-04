using System.Globalization;
using System.Text;
using GitStation.Core.Projetos;

namespace GitStation.Core.Historico;

public sealed record FiltroDeAlteracoes(string Arquivo, string Texto, DateTimeOffset? Desde, bool TodasReferencias = false,
    DateTimeOffset? Ate = null, string? NomeDeBranch = null, bool PeriodoExato = false);

public sealed record AlteracaoEncontrada(string Hash, DateTimeOffset Data, string Assunto, string Caminho)
{
    public string HashCurto => Hash[..Math.Min(Hash.Length, 10)];
}

public sealed record AlteracoesEncontradas(IReadOnlyList<AlteracaoEncontrada> Itens, bool Truncada);

/// <summary>Busca no histórico local. O Git cruza a restrição de caminho com as linhas alteradas na mesma chamada.</summary>
public sealed class BuscaDeAlteracoes(IGit git)
{
    internal const int MaximoDeCommits = 100;
    internal const int MaximoDeResultados = 500;
    static readonly Version VersaoMinimaDoPeriodoExato = new(2, 37);

    public async Task<Resultado<AlteracoesEncontradas>> BuscarAsync(string repo, FiltroDeAlteracoes filtro, CancellationToken cancelar = default)
    {
        cancelar.ThrowIfCancellationRequested();
        var arquivo = filtro.Arquivo.Trim().Replace('\\', '/');
        if (arquivo.Length == 0 && string.IsNullOrWhiteSpace(filtro.Texto))
            return Resultado.Falha<AlteracoesEncontradas>("Informe o arquivo ou o texto nas linhas alteradas.");
        if (arquivo.Contains('\0') || filtro.Texto.IndexOfAny(['\0', '\r', '\n']) >= 0)
            return Resultado.Falha<AlteracoesEncontradas>("Use um caminho válido e um texto de uma linha.");
        if (filtro.Desde > filtro.Ate)
            return Resultado.Falha<AlteracoesEncontradas>("A data inicial precisa ser anterior ou igual à data final.");

        if (filtro is { PeriodoExato: true, Desde: not null } && await ValidarVersaoDoPeriodoExatoAsync(repo, cancelar) is { } erro)
            return Resultado.Falha<AlteracoesEncontradas>(erro);

        var args = Git.Em(repo).Comando("log").Opcao("--date-order").Opcao("--name-only").Opcao("-z")
            .Opcao("--format=tformat:%x00%H%x00%ct%x00%s").Opcao($"--max-count={MaximoDeCommits + 1}")
            .Opcao("--diff-merges=first-parent").Opcao("--no-ext-diff").Opcao("--no-textconv");
        if (filtro.Desde is { } desde)
        {
            var opcao = filtro.PeriodoExato ? "--since-as-filter=" : "--since=";
            args = args.Opcao(opcao + desde.ToString("O", CultureInfo.InvariantCulture));
        }
        if (filtro.Ate is { } ate) args = args.Opcao("--until=" + ate.ToString("O", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
            args = args.Opcao("-i").Opcao("-G", Escapar(filtro.Texto, @"\.^$|?*+()[]{}"));

        if (!string.IsNullOrWhiteSpace(filtro.NomeDeBranch))
        {
            var pontas = await PontasPorNomeAsync(repo, filtro.NomeDeBranch.Trim(), cancelar);
            cancelar.ThrowIfCancellationRequested();
            if (!pontas.EhOk) return Resultado.Falha<AlteracoesEncontradas>(pontas.Erro);
            if (pontas.Valor.Length == 0) return Resultado.Ok(new AlteracoesEncontradas([], false));
            args = args.Opcao("--stdin").ComEntrada(pontas.Valor);
        }
        else args = filtro.TodasReferencias ? args.Opcao("--all") : args.Argumento("HEAD");
        args = args.Caminhos(CaminhosDeBusca(arquivo));
        var bruto = await git.ExecutarAsync(args.ComTimeout(ConsultasGit.TempoLongo), cancelar);
        cancelar.ThrowIfCancellationRequested();
        return bruto.Mapear(s => Interpretar(s.Texto));
    }

    async Task<Erro?> ValidarVersaoDoPeriodoExatoAsync(string repo, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Opcao("--version"), cancelar);
        cancelar.ThrowIfCancellationRequested();
        const string prefixo = "git version ";
        var linha = saida.PrimeiraLinha();
        if (!saida.Sucesso || !linha.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase)
            || !Version.TryParse(string.Join('.', linha[prefixo.Length..].Split('.').Take(2)), out var versao))
            return new Erro("Não foi possível confirmar a versão do Git para usar o período exato.",
                AcaoSugerida: "Verifique a instalação do Git ou selecione outro período.");

        return versao >= VersaoMinimaDoPeriodoExato ? null
            : new Erro($"O período exato exige Git 2.37 ou mais recente. Versão instalada: {linha[prefixo.Length..]}.",
                AcaoSugerida: "Atualize o Git ou selecione outro período.");
    }

    async Task<Resultado<byte[]>> PontasPorNomeAsync(string repo, string trecho, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(refname)%09%(objectname)%09%(symref)")
            .Argumento("refs/heads").Argumento("refs/remotes");
        var referencias = await git.ExecutarAsync(args, cancelar);
        return referencias.Mapear(r =>
        {
            var hashes = SelecionarPontas(r.Texto, trecho);
            return hashes.Count == 0 ? [] : Encoding.ASCII.GetBytes(string.Join('\n', hashes) + "\n");
        });
    }

    internal static IReadOnlyList<string> SelecionarPontas(string referencias, string trecho)
    {
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var linha in referencias.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var campos = linha.TrimEnd('\r').Split('\t');
            if (campos is not [var referencia, var hash, ""]) continue;
            string nome;
            if (referencia.StartsWith("refs/heads/", StringComparison.Ordinal)) nome = referencia["refs/heads/".Length..];
            else if (referencia.StartsWith("refs/remotes/", StringComparison.Ordinal))
            {
                var remota = referencia["refs/remotes/".Length..];
                var separador = remota.IndexOf('/');
                if (separador < 0) continue;
                nome = remota[(separador + 1)..];
            }
            else continue;
            if (nome.Contains(trecho, StringComparison.OrdinalIgnoreCase)) hashes.Add(hash);
        }
        return [.. hashes];
    }

    public async Task BuscarProjetosAsync(IEnumerable<Projeto> projetos, FiltroDeAlteracoes filtro,
        Func<Projeto, Resultado<AlteracoesEncontradas>, Task> receber, CancellationToken cancelar)
    {
        await Parallel.ForEachAsync(projetos.DistinctBy(p => p.Caminho, StringComparer.OrdinalIgnoreCase),
            new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = cancelar }, async (projeto, ct) =>
            {
                var resultado = await BuscarAsync(projeto.Caminho, filtro, ct);
                ct.ThrowIfCancellationRequested();
                await receber(projeto, resultado);
            });
    }

    static IReadOnlyList<string> CaminhosDeBusca(string caminho)
    {
        if (caminho.Length == 0) return [];
        if (caminho.Contains('/')) return [":(literal,icase)" + caminho];
        // O Git for Windows normaliza barras invertidas no pathspec. Classes preservam os caracteres literais.
        var nome = ":(glob,icase)**/" + string.Concat(caminho.Select(c => "*?[]".Contains(c) ? "[" + c + "]" : c.ToString()));
        return caminho.Contains('.') ? [nome] : [nome, nome + ".*"];
    }

    static string Escapar(string valor, string especiais) =>
        string.Concat(valor.Select(c => especiais.Contains(c) ? "\\" + c : c.ToString()));

    internal static AlteracoesEncontradas Interpretar(string resposta)
    {
        var itens = new List<AlteracaoEncontrada>();
        var campos = resposta.Split('\0');
        var commits = 0;
        for (var i = 0; i + 3 < campos.Length; )
        {
            if (campos[i].Length != 0 || !long.TryParse(campos[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var segundos))
            {
                i++;
                continue;
            }
            var hash = campos[i + 1];
            var assunto = campos[i + 3];
            var data = DateTimeOffset.FromUnixTimeSeconds(segundos);
            i += 4;
            if (++commits > MaximoDeCommits) return new(itens, true);
            for (var primeiro = true; i < campos.Length && campos[i].Length > 0; i++, primeiro = false)
            {
                var caminho = campos[i];
                if (primeiro && caminho.StartsWith('\n')) caminho = caminho[1..];
                if (caminho.Length == 0) continue;
                if (itens.Count == MaximoDeResultados) return new(itens, true);
                itens.Add(new(hash, data, assunto, caminho));
            }
        }
        return new(itens, false);
    }
}
