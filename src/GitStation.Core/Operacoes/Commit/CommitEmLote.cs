using System.Text;
using GitStation.Core.Estado;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Push;

namespace GitStation.Core.Operacoes.Commit;

/// <param name="IncluirNovos">Sem a opção só entram arquivos versionados (<c>add -u</c>); com ela, também os novos (<c>add -A</c>).</param>
/// <param name="Push">Envia ao origin logo após cada commit.</param>
/// <param name="PublicarNova">Ao fazer push, permite criar a branch no origin.</param>
/// <param name="SomenteStaging">Usa o índice como está, sem preparar mudanças da área de trabalho.</param>
public sealed record OpcoesDeCommit(string Mensagem, bool IncluirNovos = false, bool Push = false, string? NovaBranch = null, bool SomenteStaging = false, bool PublicarNova = false) : IComMensagemDeCommit
{
    public IReadOnlyDictionary<string, IReadOnlyList<ArquivoAlterado>>? Selecao { get; init; }

    public string MensagemDeCommit => Mensagem;

    public bool Inclui(ArquivoAlterado arquivo) => SomenteStaging ? arquivo.EstaEmStaging : IncluirNovos || arquivo.Tipo != TipoAlteracao.Novo;
}

public sealed record ResultadoDeCommit(string Hash, int Arquivos, bool Enviado);

/// <summary>Projeto na prévia, com as alterações preparadas, locais e não versionadas.</summary>
public sealed record PreviaDeCommit(Projeto Projeto, string Branch, int Versionados, int NaoVersionados, bool Ignorado, string Situacao, IReadOnlyList<ArquivoAlterado> Arquivos)
{
    public bool SemAlteracoes => Versionados == 0 && NaoVersionados == 0;
    public bool PrecisaDeBranch => !Ignorado && !SemAlteracoes && Branch.Length == 0;
}

/// <summary>Mesma mensagem em vários projetos. A convenção de commit é conferida pelo decorador antes de chegar aqui.</summary>
public sealed class CommitEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, LeitorDeEstado estados, EnvioParaOrigin envio)
    : OperacaoEmLote<OpcoesDeCommit, ResultadoDeCommit>(projetos, dialogos, progresso)
{
    public override string Id => "git.commit";

    public override string Nome => "Commit";

    public Task<IReadOnlyList<PreviaDeCommit>> ListarAsync(IEnumerable<Projeto> alvo, CancellationToken cancelar = default) =>
        EmParalelo.MapearAsync(alvo, async (projeto, c) =>
        {
            var e = await estados.LerAsync(projeto, c);
            var motivo = MotivoParaIgnorar(e);
            var arquivos = motivo is null && e.Alteracoes + e.NaoVersionados > 0
                ? await new ServicoDiff(git).ListarPreviaDeCommitAsync(projeto.Caminho, c)
                : [];
            return new PreviaDeCommit(projeto, e.Detached ? "" : e.Branch, e.Alteracoes, e.NaoVersionados, motivo is not null, motivo ?? "", arquivos);
        }, cancelar);

    protected override Erro? Validar(OpcoesDeCommit opcoes, IReadOnlyList<Projeto> alvo) =>
        string.IsNullOrWhiteSpace(opcoes.Mensagem) ? new Erro(Mensagens.Ler("CommitInformeMensagem"))
        : opcoes is { SomenteStaging: true, IncluirNovos: true } ? new Erro(Mensagens.Ler("CommitUmEscopo"))
        : base.Validar(opcoes, alvo);

    protected override async Task<ResultadoDoProjeto<ResultadoDeCommit>> ExecutarEmProjeto(Projeto projeto, OpcoesDeCommit opcoes, CancellationToken cancelar)
    {
        var e = await estados.LerAsync(projeto, cancelar);
        if (MotivoParaIgnorar(e) is { } motivo) return ResultadoDoProjeto<ResultadoDeCommit>.Aviso(Mensagens.Formatar("PushIgnorado", motivo));
        var novaBranch = opcoes.NovaBranch?.Trim();
        if (e.Detached && string.IsNullOrEmpty(novaBranch))
            return ResultadoDoProjeto<ResultadoDeCommit>.Aviso(Mensagens.Ler("CommitIgnoradoDetached"));

        var selecionados = opcoes.Selecao?.GetValueOrDefault(projeto.Caminho, []);
        var arquivos = selecionados?.Count ?? (opcoes.SomenteStaging
            ? (await LerArquivosAsync(projeto.Caminho, cancelar)).Count(opcoes.Inclui)
            : e.Alteracoes + (opcoes.IncluirNovos ? e.NaoVersionados : 0));
        if (arquivos == 0)
        {
            if (opcoes.SomenteStaging) return ResultadoDoProjeto<ResultadoDeCommit>.Aviso(Mensagens.Ler("CommitSemStaging"));
            return ResultadoDoProjeto<ResultadoDeCommit>.Aviso(Mensagens.Ler("CommitSemAlteracoes") +
                (e.NaoVersionados > 0 ? Mensagens.Formatar("CommitHaNaoVersionados", Plural.De(e.NaoVersionados, "ArquivosNaoVersionados")) : ""));
        }

        var branch = e.Branch;
        if (!string.IsNullOrEmpty(novaBranch))
        {
            var criar = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("switch").Opcao("-c", novaBranch), cancelar);
            if (!criar.EhOk) return ResultadoDoProjeto<ResultadoDeCommit>.Falha(new Erro(Mensagens.Formatar("CommitNaoCriouBranch", novaBranch), criar.Erro.ToString()));
            branch = novaBranch;
        }

        if (selecionados is null && !opcoes.SomenteStaging)
        {
            var preparo = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("add").Opcao(opcoes.IncluirNovos ? "-A" : "-u"), cancelar);
            if (!preparo.EhOk) return ResultadoDoProjeto<ResultadoDeCommit>.Falha(new Erro(Mensagens.Ler("CommitNaoPreparou"), preparo.Erro.ToString()));
        }

        var falha = await CommitarAsync(git, projeto.Caminho, opcoes.Mensagem, cancelar, selecionados: selecionados, staging: opcoes.SomenteStaging);
        if (falha is not null) return ResultadoDoProjeto<ResultadoDeCommit>.Falha(Mensagens.Formatar("CommitFalhou", falha), null, Mensagens.Ler("CommitHook"));

        var hash = (await git.ExecutarBrutoAsync(Git.Em(projeto.Caminho).Comando("rev-parse").Opcao("--short").Argumento("HEAD"), cancelar)).PrimeiraLinha().Trim();
        var texto = Mensagens.Formatar("CommitTexto", hash, branch, Plural.De(arquivos, "Arquivos"));
        var resultadoDoCommit = new ResultadoDeCommit(hash, arquivos, false);
        return opcoes.Push
            ? await EnviarAsync(envio, projeto.Caminho, branch, resultadoDoCommit, texto, opcoes.PublicarNova, cancelar)
            : ResultadoDoProjeto<ResultadoDeCommit>.Ok(resultadoDoCommit, texto);
    }

    protected override Task<ConclusaoDoLote<ResultadoDeCommit>> ConcluirAsync(
        OpcoesDeCommit opcoes, IReadOnlyList<ItemDoLote<ResultadoDeCommit>> itens, bool interrompido, CancellationToken cancelar) =>
        Task.FromResult(new ConclusaoDoLote<ResultadoDeCommit>
        {
            Observacoes = opcoes.Push ? [] : [new(Mensagens.Ler("CommitSoNesteComputador"))],
        });

    internal static async Task<ResultadoDoProjeto<ResultadoDeCommit>> EnviarAsync(EnvioParaOrigin envio, string repo, string branch, ResultadoDeCommit commit,
        string texto, bool publicarNova, CancellationToken cancelar)
    {
        var plano = await envio.PrepararAsync(repo, branch, "origin", usarUpstream: true, cancelar);
        if (plano.EhOk && plano.Valor.Nova && !publicarNova)
            return ResultadoDoProjeto<ResultadoDeCommit>.Aviso(
                Mensagens.Formatar("CommitPushIgnorado", texto, plano.Valor.Destino), commit);

        var enviado = plano.EhOk
            ? await envio.EnviarAsync(repo, plano.Valor, forcar: false, publicarNova, [], cancelar)
            : Resultado.Falha<string>(plano.Erro);
        return enviado.EhOk
            ? ResultadoDoProjeto<ResultadoDeCommit>.Ok(commit with { Enviado = true }, Mensagens.Formatar("CommitPushOk", texto, enviado.Valor))
            : ResultadoDoProjeto<ResultadoDeCommit>.Falha(Mensagens.Formatar("CommitPushFalhou", texto, enviado.Erro.Causa));
    }

    static async Task<string?> PrepararIndiceAsync(IGit git, string repo, string indice,
        IReadOnlyList<ArquivoAlterado> selecionados, bool staging, CancellationToken cancelar)
    {
        // O índice temporário parte do HEAD. Só os caminhos marcados vêm do índice real.
        var estado = await new ServicoDiff(git).ListarAsync(repo, cancelar);
        if (!estado.EhOk || selecionados.Except(estado.Valor).Any()) return Mensagens.Ler("CommitNaoPreparou");
        var caminhos = selecionados.SelectMany(a => a.Antigo is { Length: > 0 } antigo && a.Tipo == TipoAlteracao.Renomeado
            ? new[] { antigo, a.Caminho } : [a.Caminho]).Distinct(StringComparer.Ordinal).ToArray();
        static GitArgs ComArquivos(GitArgs comando, string[] nomes) =>
            comando.Opcao("--pathspec-from-file=-").Opcao("--pathspec-file-nul")
                .ComEntrada(Encoding.UTF8.GetBytes(string.Join('\0', nomes) + "\0"));
        var literal = Git.Em(repo).Opcao("--literal-pathspecs");
        var isolado = literal with { Indice = indice };
        var head = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Argumento("HEAD"), cancelar);
        if (!head.Sucesso)
        {
            var branch = await git.ExecutarAsync(Git.Em(repo).Comando("symbolic-ref").Argumento("HEAD"), cancelar);
            if (!branch.EhOk) return branch.Erro.ToString();
        }
        var baseDoCommit = await git.ExecutarAsync(isolado.Comando("read-tree").Argumento(head.Sucesso ? "HEAD" : "--empty"), cancelar);
        if (!baseDoCommit.EhOk) return baseDoCommit.Erro.ToString();
        if (caminhos.Length > 0)
        {
            var trabalho = selecionados.Where(a => a.CodigoStatus is not [_, ' ']).Select(a => a.Caminho).ToArray();
            if (!staging && trabalho.Length > 0)
            {
                var preparar = await git.ExecutarAsync(ComArquivos(literal.Comando("add").Opcao("-A"), trabalho), cancelar);
                if (!preparar.EhOk) return preparar.Erro.ToString();
            }
            var arvore = await git.ExecutarAsync(Git.Em(repo).Comando("write-tree"), cancelar);
            if (!arvore.EhOk) return arvore.Erro.ToString();
            var copiar = await git.ExecutarAsync(ComArquivos(isolado.Comando("reset").Opcao("-q").Argumento(arvore.Valor.Texto.Trim()), caminhos), cancelar);
            if (!copiar.EhOk) return copiar.Erro.ToString();
        }
        return null;
    }

    // Mensagem num arquivo temporário (várias linhas, sem problema de aspas); hook que recusa devolve o motivo.
    internal static async Task<string?> CommitarAsync(IGit git, string repo, string mensagem, CancellationToken cancelar, bool amend = false,
        IReadOnlyList<ArquivoAlterado>? selecionados = null, bool staging = false)
    {
        var arquivo = Path.Combine(Path.GetTempPath(), "gitstation-commit-" + Guid.NewGuid().ToString("N") + ".txt");
        var indice = arquivo + ".index";
        await File.WriteAllTextAsync(arquivo, mensagem.Trim() + "\n", new UTF8Encoding(false), cancelar);
        try
        {
            var args = Git.Em(repo).Comando("commit");
            if (selecionados is not null)
            {
                var erro = await PrepararIndiceAsync(git, repo, indice, selecionados, staging, cancelar);
                if (erro is not null) return erro;
                args = args with { Indice = indice };
            }
            if (amend) args = args.Opcao("--amend");
            var saida = await git.ExecutarBrutoAsync(args.Opcao("-F").Argumento(arquivo), cancelar);
            if (saida.Sucesso) return null;
            var texto = saida.TextoErro.Trim().Length > 0 ? saida.TextoErro : saida.Texto;
            return texto.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? Mensagens.Ler("CommitGitRecusou");
        }
        finally
        {
            try { File.Delete(arquivo); File.Delete(indice); } catch (IOException) { }
        }
    }

    static string? MotivoParaIgnorar(EstadoDoProjeto e) =>
        e.Falha.Length > 0 ? e.Falha
        : e.Operacao.Length > 0 ? Mensagens.Formatar("CommitConcluaAntes", e.Operacao)
        : null;

    async Task<IReadOnlyList<ArquivoAlterado>> LerArquivosAsync(string repo, CancellationToken cancelar) =>
        (await new ServicoDiff(git).ListarAsync(repo, cancelar)).ValorOu([]);
}
