namespace GitStation.Core.Operacoes.EmAndamento;

public enum TipoEmAndamento { Nenhuma, Rebase, CherryPick, Revert, Merge, Am }

public enum PassoDaOperacao { Continuar, Pular, Abortar }

/// <param name="JaConfirmado">Quem chama já perguntou ao usuário (ex.: o reset que oferece abortar o merge antes).</param>
public sealed record PedidoDeControle(Projeto Projeto, PassoDaOperacao Passo, bool JaConfirmado = false);

/// <summary>Os nomes e o que cada operação pela metade aceita. Merge não tem "pular": só concluir ou abortar.</summary>
public static class OperacoesEmAndamento
{
    /// <summary>Lê o texto de <see cref="ConsultasGit.OperacaoEmAndamentoAsync"/>, que sai no idioma da interface.</summary>
    public static TipoEmAndamento Tipo(string descricao) =>
        descricao == Mensagens.Ler("EmAndamentoRebase") ? TipoEmAndamento.Rebase
        : descricao == Mensagens.Ler("EmAndamentoCherryPick") ? TipoEmAndamento.CherryPick
        : descricao == Mensagens.Ler("EmAndamentoRevert") ? TipoEmAndamento.Revert
        : descricao == Mensagens.Ler("EmAndamentoMerge") ? TipoEmAndamento.Merge
        : descricao == Mensagens.Ler("EmAndamentoAm") ? TipoEmAndamento.Am
        : TipoEmAndamento.Nenhuma;

    public static string Nome(TipoEmAndamento tipo) => tipo switch
    {
        TipoEmAndamento.Rebase => "Rebase",
        TipoEmAndamento.CherryPick => "Cherry-pick",
        TipoEmAndamento.Revert => "Revert",
        TipoEmAndamento.Merge => "Merge",
        TipoEmAndamento.Am => "git am",
        _ => "",
    };

    public static bool PodePular(TipoEmAndamento tipo) => tipo is TipoEmAndamento.Rebase or TipoEmAndamento.CherryPick or TipoEmAndamento.Revert or TipoEmAndamento.Am;

    /// <summary>Texto do "continuar": no merge é o commit que conclui.</summary>
    public static string TextoDeContinuar(TipoEmAndamento tipo) => tipo == TipoEmAndamento.Merge ? Mensagens.Ler("EmAndamentoConcluirMerge") : Mensagens.Formatar("EmAndamentoContinuar", Nome(tipo).ToLowerInvariant());
}

/// <summary>
/// Continua, pula ou aborta o rebase, cherry-pick, revert, merge ou git am que ficou pela metade (normalmente por conflito).
/// Não é destrutiva para a proteção de branches: abortar devolve a branch ao estado de antes, e um merge travado numa
/// branch protegida precisa poder ser abortado.
/// </summary>
public sealed class ControlarOperacaoEmAndamento(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<PedidoDeControle, Nada>(projetos, dialogos, progresso)
{
    public override string Id => "git.controlar-em-andamento";
    public override string Nome => Mensagens.Ler("EmAndamentoOperacao");

    public override IReadOnlyList<Projeto> ProjetosAlvo(PedidoDeControle opcoes) => [opcoes.Projeto];

    protected override async Task<Previa?> MontarPreviaAsync(PedidoDeControle opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        if (opcoes.JaConfirmado) return null;
        var tipo = OperacoesEmAndamento.Tipo(await consultas.OperacaoEmAndamentoAsync(opcoes.Projeto.Caminho, cancelar));
        var nome = OperacoesEmAndamento.Nome(tipo);
        return opcoes.Passo switch
        {
            PassoDaOperacao.Pular => new(Mensagens.Ler("EmAndamentoPularCommit"), Mensagens.Formatar("EmAndamentoPularDescarta", nome), [opcoes.Projeto.Nome]) { Destrutiva = true },
            PassoDaOperacao.Abortar => new(Mensagens.Formatar("EmAndamentoAbortar", nome.ToLowerInvariant()),
                Mensagens.Formatar("EmAndamentoAbortarVolta", opcoes.Projeto.Nome, nome.ToLowerInvariant()), [opcoes.Projeto.Nome]) { Destrutiva = true },
            _ => null,
        };
    }

    protected override async Task<ResultadoDoProjeto<Nada>> ExecutarEmProjeto(Projeto projeto, PedidoDeControle opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var tipo = OperacoesEmAndamento.Tipo(await consultas.OperacaoEmAndamentoAsync(repo, cancelar));
        if (tipo == TipoEmAndamento.Nenhuma) return ResultadoDoProjeto<Nada>.Falha(Mensagens.Ler("EmAndamentoNenhuma"));
        if (opcoes.Passo == PassoDaOperacao.Pular && !OperacoesEmAndamento.PodePular(tipo))
            return ResultadoDoProjeto<Nada>.Falha(Mensagens.Formatar("EmAndamentoSemPular", OperacoesEmAndamento.Nome(tipo)));

        var resultado = await git.ExecutarAsync(Comando(repo, tipo, opcoes.Passo), cancelar);
        if (!resultado.EhOk) return ResultadoDoProjeto<Nada>.Falha(resultado.Erro);
        var feito = opcoes.Passo switch
        {
            PassoDaOperacao.Abortar => Mensagens.Ler("EmAndamentoAbortado"),
            PassoDaOperacao.Pular => Mensagens.Ler("EmAndamentoCommitPulado"),
            _ => Mensagens.Ler("EmAndamentoContinuado"),
        };
        return ResultadoDoProjeto<Nada>.Ok(default, Mensagens.Formatar("EmAndamentoFeito", OperacoesEmAndamento.Nome(tipo), feito));
    }

    static GitArgs Comando(string repo, TipoEmAndamento tipo, PassoDaOperacao passo)
    {
        if (tipo == TipoEmAndamento.Merge)
            return passo == PassoDaOperacao.Abortar
                ? Git.Em(repo).Comando("merge").Opcao("--abort")
                : Git.Em(repo).Comando("commit").Opcao("--no-edit");
        var comando = tipo switch
        {
            TipoEmAndamento.Rebase => "rebase",
            TipoEmAndamento.CherryPick => "cherry-pick",
            TipoEmAndamento.Am => "am",
            _ => "revert",
        };
        var opcao = passo switch
        {
            PassoDaOperacao.Continuar => "--continue",
            PassoDaOperacao.Pular => "--skip",
            _ => "--abort",
        };
        return Git.Em(repo).Config("core.editor", "true").Comando(comando).Opcao(opcao);
    }
}
