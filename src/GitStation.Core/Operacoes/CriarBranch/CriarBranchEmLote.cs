using GitStation.Core.Operacoes.Checkout;
using GitStation.Core.Operacoes.Decoradores;

namespace GitStation.Core.Operacoes.CriarBranch;

/// <param name="Base">Vazia cria a partir do commit atual; senão origin, depois local, depois tag.</param>
/// <param name="Publicar">Faz push da branch criada.</param>
/// <param name="Forcar">Permite reposicionar uma branch local existente após confirmação.</param>
public sealed record OpcoesDeCriarBranch(string Nome, string Base = "", bool Publicar = false, bool Forcar = false);

/// <param name="Criada">Falso quando não foi possível criar.</param>
public sealed record ResultadoDeCriarBranch(bool Criada, bool Publicada = false);

/// <summary>A branch nova nunca acompanha a base: <c>--no-track</c>, e o push -u liga ao origin dela mesma.</summary>
public sealed class CriarBranchEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas,
    AlinhamentoDeCheckout? alinhamento = null, IRegrasDeProtecao? protecao = null)
    : OperacaoEmLote<OpcoesDeCriarBranch, ResultadoDeCriarBranch>(projetos, dialogos, progresso)
{
    public override string Id => "git.criar-branch";

    public override string Nome => Mensagens.Ler("CriarBranchNome");

    protected override async Task<Erro?> ValidarAsync(OpcoesDeCriarBranch opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        await consultas.NomeDeBranchValidoAsync(opcoes.Nome, cancelar)
            ? Validar(opcoes, alvo)
            : new Erro(Mensagens.Formatar("BranchNomeInvalido", opcoes.Nome));

    protected override async Task<ResultadoDoProjeto<ResultadoDeCriarBranch>> ExecutarEmProjeto(Projeto projeto, OpcoesDeCriarBranch opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        await consultas.AtualizarRefsAsync(repo, cancelar);
        var existeLocal = await consultas.RefExisteAsync(repo, "refs/heads/" + opcoes.Nome, cancelar);
        if (existeLocal && !opcoes.Forcar)
            return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(Mensagens.Formatar("CriarBranchJaExiste", opcoes.Nome), null, Mensagens.Ler("CriarBranchUseCheckout"));

        var pedida = opcoes.Base.Trim();
        var referencia = pedida.Length == 0 ? "HEAD" : (await consultas.ResolverBaseAsync(repo, pedida, cancelar))?.Ref;
        if (referencia is null) return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(Mensagens.Formatar("CriarBranchBaseNaoExiste", pedida));

        if (existeLocal) return await SobrescreverAsync(projeto, opcoes, referencia, cancelar);

        var criar = await CriarAsync(repo, opcoes.Nome, referencia, sobrescrever: false, cancelar);
        if (!criar.EhOk)
            return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(new Erro(Mensagens.Ler("CriarBranchNaoCriou"), criar.Erro.ToString(), Mensagens.Ler("CheckoutVerifique")));

        return opcoes.Publicar
            ? await PublicarAsync(repo, opcoes.Nome, cancelar)
            : ResultadoDoProjeto<ResultadoDeCriarBranch>.Ok(new(true), Mensagens.Formatar("CriarBranchCriada", opcoes.Nome));
    }

    async Task<ResultadoDoProjeto<ResultadoDeCriarBranch>> SobrescreverAsync(
        Projeto projeto, OpcoesDeCriarBranch opcoes, string referencia, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if ((protecao ?? RegrasDeProtecao.Padrao).Protegida(opcoes.Nome))
            return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(Mensagens.Formatar("ProtecaoBloqueada", Nome),
                Mensagens.Formatar("ProtecaoBranchEm", $"{projeto.Nome} ({opcoes.Nome})"));
        var anterior = await LerEstadoAsync(repo, opcoes.Nome, cancelar);
        var destino = await ResolverCommitAsync(repo, referencia, cancelar);
        if (anterior.Ponta.Length == 0 || destino.Length == 0) return Falha(Mensagens.Ler("CriarBranchEstadoMudou"));

        var previa = new Previa(Nome, Mensagens.Formatar("CriarBranchConfirmarForce", opcoes.Nome),
            [projeto.Nome, Mensagens.Formatar("ResetDe", anterior.Ponta), Mensagens.Formatar("ResetPara", destino)]) { Destrutiva = true };
        if (!await Dialogos.ConfirmarAsync(previa)) return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(Erro.Cancelado);
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento) return Falha(andamento);
        if (await LerEstadoAsync(repo, opcoes.Nome, cancelar) != anterior) return Falha(Mensagens.Ler("CriarBranchEstadoMudou"));

        var backup = $"backup/branch-{Guid.NewGuid():N}";
        var guardou = await git.ExecutarAsync(Git.Em(repo).Comando("branch").Caminhos([backup, anterior.Ponta]), cancelar);
        if (!guardou.EhOk) return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(guardou.Erro);

        return await TrocarComBackupAsync(repo, opcoes, destino, backup, anterior.Ponta, cancelar);
    }

    async Task<ResultadoDoProjeto<ResultadoDeCriarBranch>> TrocarComBackupAsync(
        string repo, OpcoesDeCriarBranch opcoes, string destino, string backup, string pontaDoBackup, CancellationToken cancelar)
    {
        var troca = await CriarAsync(repo, opcoes.Nome, destino, sobrescrever: true, cancelar);
        var nota = Mensagens.Formatar("CriarBranchBackup", backup);
        if (!troca.EhOk)
            return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(new Erro(Mensagens.Ler("CriarBranchNaoCriou"), troca.Erro + " " + nota));

        var resultado = opcoes.Publicar
            ? await PublicarAsync(repo, opcoes.Nome, cancelar)
            : ResultadoDoProjeto<ResultadoDeCriarBranch>.Ok(new(true), Mensagens.Formatar("CriarBranchSobrescrita", opcoes.Nome));
        if (resultado.Situacao != Situacao.Ok)
            return resultado with { Mensagem = resultado.Mensagem + " " + nota };

        var remover = Git.Em(repo).Comando("update-ref").Opcao("--no-deref").Opcao("-d")
            .Caminhos(["refs/heads/" + backup, pontaDoBackup]);
        var limpeza = await git.ExecutarAsync(remover, cancelar);
        return limpeza.EhOk ? resultado : resultado with
        {
            Situacao = Situacao.Aviso,
            Mensagem = resultado.Mensagem + " " + Mensagens.Formatar("CriarBranchLimpezaBackupFalhou", backup, limpeza.Erro),
        };
    }

    Task<Resultado<SaidaProcesso>> CriarAsync(string repo, string nome, string referencia, bool sobrescrever, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("checkout").Opcao("--no-track");
        if (sobrescrever) args = args.Opcao("--no-overwrite-ignore");
        return git.ExecutarAsync(args.Opcao(sobrescrever ? "-B" : "-b", nome).Argumento(referencia).Opcao("--"), cancelar);
    }

    async Task<(string Branch, string Head, string Status, string Ponta)> LerEstadoAsync(string repo, string nome, CancellationToken cancelar) =>
        (await consultas.BranchAtualAsync(repo, cancelar), await ResolverCommitAsync(repo, "HEAD", cancelar),
            await consultas.StatusCurtoAsync(repo, cancelar), await ResolverCommitAsync(repo, "refs/heads/" + nome, cancelar));

    async Task<string> ResolverCommitAsync(string repo, string referencia, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options").Argumento(referencia + "^{commit}");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        return saida.Sucesso ? saida.PrimeiraLinha().Trim() : "";
    }

    static ResultadoDoProjeto<ResultadoDeCriarBranch> Falha(string mensagem) => ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(mensagem);

    protected override async Task<ConclusaoDoLote<ResultadoDeCriarBranch>> ConcluirAsync(
        OpcoesDeCriarBranch opcoes, IReadOnlyList<ItemDoLote<ResultadoDeCriarBranch>> itens, bool interrompido, CancellationToken cancelar)
    {
        if (alinhamento is null || string.IsNullOrWhiteSpace(opcoes.Base)) return new();

        var trocas = itens.Select(i => new ItemDoLote<ResultadoDeCheckout>(i.Projeto,
            new(i.Resultado.Situacao, i.Resultado.Mensagem, new(i.Resultado.Dados?.Criada == true)))).ToArray();
        var conclusao = await alinhamento.AplicarAsync(trocas, interrompido, cancelar);
        return new()
        {
            Itens = [.. conclusao.Itens.Select(i => new ItemDoLote<ResultadoDeCriarBranch>(i.Projeto,
                new(i.Resultado.Situacao, i.Resultado.Mensagem, Erro: i.Resultado.Erro)))],
            Observacoes = conclusao.Observacoes,
        };
    }

    async Task<ResultadoDoProjeto<ResultadoDeCriarBranch>> PublicarAsync(string repo, string nome, CancellationToken cancelar)
    {
        var push = await git.ExecutarAsync(Git.Em(repo).Comando("push").Opcao("-u").Argumento("origin").Argumento(nome).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return push.EhOk
            ? ResultadoDoProjeto<ResultadoDeCriarBranch>.Ok(new(true, true), Mensagens.Formatar("CriarBranchPublicada", nome))
            : ResultadoDoProjeto<ResultadoDeCriarBranch>.Aviso(Mensagens.Formatar("CriarBranchPushFalhou", nome, push.Erro), new(true));
    }
}
