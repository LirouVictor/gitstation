using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.RebaseInterativo;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>Como cada ação aparece: rótulo, cor da etiqueta, ícone do botão e letra do teclado (a mesma do arquivo de rebase do git).</summary>
public sealed record AcaoVisual(AcaoDoPasso Acao, string Rotulo, TomDeCor Tom, SymbolRegular Icone, Key Tecla, string Letra)
{
    public string Dica => $"{Rotulo} ({Letra})";

    public static IReadOnlyList<AcaoVisual> Todas { get; } =
    [
        new(AcaoDoPasso.Pick, Textos.Ler("RebaseAcaoManter"), TomDeCor.Azul, SymbolRegular.Checkmark24, Key.P, "P"),
        new(AcaoDoPasso.Reword, Textos.Ler("RebaseAcaoReword"), TomDeCor.Roxo, SymbolRegular.TextEditStyle24, Key.R, "R"),
        new(AcaoDoPasso.Edit, Textos.Ler("RebaseAcaoEditar"), TomDeCor.Amarelo, SymbolRegular.Wrench24, Key.E, "E"),
        new(AcaoDoPasso.Squash, Textos.Ler("RebaseAcaoSquash"), TomDeCor.Verde, SymbolRegular.Merge24, Key.S, "S"),
        new(AcaoDoPasso.Fixup, Textos.Ler("RebaseAcaoFixup"), TomDeCor.Verde, SymbolRegular.ArrowMinimizeVertical24, Key.F, "F"),
        new(AcaoDoPasso.Drop, Textos.Ler("RebaseAcaoDescartar"), TomDeCor.Vermelho, SymbolRegular.Delete24, Key.D, "D"),
        new(AcaoDoPasso.Exec, Textos.Ler("RebaseAcaoExec"), TomDeCor.Neutro, SymbolRegular.WindowConsole20, Key.X, "X"),
        new(AcaoDoPasso.Break, Textos.Ler("RebaseAcaoBreak"), TomDeCor.Neutro, SymbolRegular.Pause24, Key.B, "B"),
    ];

    public static AcaoVisual De(AcaoDoPasso acao) => Todas.First(a => a.Acao == acao);
}

/// <summary>Uma linha da lista do plano. É refeita a cada mudança do <see cref="EditorDoPlano"/>.</summary>
/// <param name="DeFora">Commit de outra branch ou tag que o usuário pôs no plano.</param>
public sealed record LinhaDoPlano(int Posicao, PassoDoPlano Passo, CommitResumido? Commit, string Mensagem, bool DeFora = false)
{
    public AcaoVisual Acao => AcaoVisual.De(Passo.Acao);

    public string Curto => Commit?.Curto ?? "";

    public string Texto => Passo.Acao switch
    {
        AcaoDoPasso.Exec => Passo.Comando.Length > 0 ? Passo.Comando : Textos.Ler("RebaseExecSemComando"),
        AcaoDoPasso.Break => Textos.Ler("RebaseBreakDescricao"),
        _ => Mensagem,
    };

    public bool Descartado => Passo.Acao == AcaoDoPasso.Drop;

    public bool EhCommit => Passo.EhCommit;

    /// <summary>De onde veio o commit de fora: a branch ou tag escolhida, ou só "de fora" quando entrou pelo hash.</summary>
    public string Procedencia => !DeFora ? "" : Commit?.Origem is { Length: > 0 } origem ? Textos.Formatar("RebaseDeOrigem", origem) : Textos.Ler("RebaseDeFora");

    /// <summary>A mensagem e, no commit de fora, de onde ele veio (a lista não tem largura para os dois).</summary>
    public string Dica => DeFora ? $"{Texto} · {Procedencia}" : Texto;

    public string NomeAcessivel => DeFora ? $"{Acao.Rotulo} · {Curto} · {Texto} · {Procedencia}" : $"{Acao.Rotulo} · {Curto} · {Texto}";
}

/// <summary>Um commit da coluna "Como fica".</summary>
public sealed record LinhaFinal(int Numero, string Mensagem, string Nota, TomDeCor TomDaNota)
{
    public string Titulo => Textos.Formatar("RebaseCommitFinalNumero", Numero);

    public bool TemNota => Nota.Length > 0;
}

/// <summary>Um passo na execução: feito, atual ou por fazer.</summary>
public sealed record LinhaDaExecucao(LinhaDoPlano Linha, EstadoDaLinha Estado)
{
    public string Marca => Estado switch { EstadoDaLinha.Feito => "✓", EstadoDaLinha.Atual => "●", _ => "" };

    public bool Atual => Estado == EstadoDaLinha.Atual;

    public bool Pendente => Estado == EstadoDaLinha.Pendente;
}

public enum EstadoDaLinha { Feito, Atual, Pendente }
