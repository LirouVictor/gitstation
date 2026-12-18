using GitStation.App.Localizacao;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.Interacao;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Pergunta ao usuário o que fazer quando merge ou rebase param num conflito: resolver (editor do GitStation), continuar, pular o
/// projeto ou abortar. Fechar a janela ou Esc aborta, que é o caminho que deixa o repositório como estava.
/// </summary>
public partial class JanelaDeDecisaoDeConflito : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    readonly JanelaConflito.Fabrica _editor;
    string _repo = "";

    public JanelaDeDecisaoDeConflito(ContextoDeJanela contexto, JanelaConflito.Fabrica editor) : base(contexto)
    {
        _editor = editor;
        InitializeComponent();
        Resultado = DecisaoDeConflito.Abortar;
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        var previa = parametro as ResolvedorDeConflitosWpf.Previa;
        if ((previa?.Conflito ?? parametro as ConflitoDoGit) is not { } conflito) return;
        _repo = conflito.Projeto.Caminho;
        Title = Textos.Formatar("ConflitoTituloDoProjeto", conflito.Operacao, conflito.Projeto.Nome);
        Descricao.Text = conflito.Descricao;
        Aviso.Text = conflito.Aviso ?? "";
        Aviso.Visibility = string.IsNullOrWhiteSpace(conflito.Aviso) ? Visibility.Collapsed : Visibility.Visible;
        var arquivos = ArquivoDoConflito.Ler(conflito.Status).Select(a => ArquivoDoConflitoVisual.De(a) with
        {
            Linhas = previa?.Linhas.GetValueOrDefault((a.Caminho, a.Codigo)),
        }).ToList();
        Arquivos.ItemsSource = arquivos;
        Arquivos.Visibility = arquivos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SemArquivos.Visibility = arquivos.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        BotaoContinuar.ToolTip = conflito.TextoContinuar;
        BotaoPular.ToolTip = conflito.TextoPular;
        BotaoAbortar.ToolTip = conflito.TextoAbortar;
        System.Windows.Automation.AutomationProperties.SetHelpText(BotaoContinuar, conflito.TextoContinuar);
        System.Windows.Automation.AutomationProperties.SetHelpText(BotaoPular, conflito.TextoPular);
        System.Windows.Automation.AutomationProperties.SetHelpText(BotaoAbortar, conflito.TextoAbortar);
        DicaDeFechar.Text = Textos.Formatar("ConflitoFecharFazOMesmoQue", conflito.TextoAbortar);
        BotaoPausar.Visibility = conflito.PermitePausar ? Visibility.Visible : Visibility.Collapsed;
        BotaoPular.Visibility = conflito.PermitePular ? Visibility.Visible : Visibility.Collapsed;
    }

    async void AoResolver(object sender, RoutedEventArgs e) => await _editor.AbrirAsync(_repo, this);

    void AoContinuar(object sender, RoutedEventArgs e) => Decidir(DecisaoDeConflito.Continuar);

    void AoPular(object sender, RoutedEventArgs e) => Decidir(DecisaoDeConflito.Pular);

    void AoAbortar(object sender, RoutedEventArgs e) => Decidir(DecisaoDeConflito.Abortar);

    void AoPausar(object sender, RoutedEventArgs e) => Decidir(DecisaoDeConflito.Pausar);

    void Decidir(DecisaoDeConflito decisao)
    {
        Resultado = decisao;
        Close();
    }
}

/// <summary>Linha da lista de arquivos da decisão de conflito: caminho e etiqueta no estilo da coluna Situação da grade.</summary>
public sealed record ArquivoDoConflitoVisual(string Caminho, EtiquetaVisual Etiqueta)
{
    public ContagemDeLinhas? Linhas { get; init; }

    public string NomeAcessivel => $"{Caminho}: {Etiqueta.Texto}";

    public static ArquivoDoConflitoVisual De(ArquivoDoConflito arquivo) =>
        new(arquivo.Caminho, new(arquivo.Situacao, arquivo.EmConflito ? TomDeCor.Vermelho : TomDeCor.Neutro));
}
