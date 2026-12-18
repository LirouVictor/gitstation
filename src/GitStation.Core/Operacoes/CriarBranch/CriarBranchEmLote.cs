using GitStation.Core.Operacoes.Checkout;

namespace GitStation.Core.Operacoes.CriarBranch;

/// <param name="Base">Vazia cria a partir do commit atual; senão origin, depois local, depois tag.</param>
/// <param name="Publicar">Faz push da branch criada.</param>
public sealed record OpcoesDeCriarBranch(string Nome, string Base = "", bool Publicar = false);

/// <param name="Criada">Falso quando não foi possível criar.</param>
public sealed record ResultadoDeCriarBranch(bool Criada, bool Publicada = false);

/// <summary>A branch nova nunca acompanha a base: <c>--no-track</c>, e o push -u liga ao origin dela mesma.</summary>
public sealed class CriarBranchEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas,
    AlinhamentoDeCheckout? alinhamento = null)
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
        if (await consultas.BranchExisteAsync(repo, opcoes.Nome, cancelar))
            return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(Mensagens.Formatar("CriarBranchJaExiste", opcoes.Nome), null, Mensagens.Ler("CriarBranchUseCheckout"));

        var pedida = opcoes.Base.Trim();
        var referencia = pedida.Length == 0 ? "HEAD" : (await consultas.ResolverBaseAsync(repo, pedida, cancelar))?.Ref;
        if (referencia is null) return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(Mensagens.Formatar("CriarBranchBaseNaoExiste", pedida));

        var criar = await git.ExecutarAsync(Git.Em(repo).Comando("checkout").Opcao("--no-track").Opcao("-b").Argumento(opcoes.Nome).Argumento(referencia), cancelar);
        if (!criar.EhOk)
            return ResultadoDoProjeto<ResultadoDeCriarBranch>.Falha(new Erro(Mensagens.Ler("CriarBranchNaoCriou"), criar.Erro.ToString(), Mensagens.Ler("CheckoutVerifique")));

        return opcoes.Publicar
            ? await PublicarAsync(repo, opcoes.Nome, cancelar)
            : ResultadoDoProjeto<ResultadoDeCriarBranch>.Ok(new(true), Mensagens.Formatar("CriarBranchCriada", opcoes.Nome));
    }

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
