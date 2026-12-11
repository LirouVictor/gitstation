using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.BuscarCommit;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.OperacoesLote;

internal sealed record LinhaDaBuscaDeCommit(Projeto Projeto, CommitAchado Achado)
{
    public CommitResumido Commit => Achado.Commit;
    public string Branches => string.Join(", ", Achado.Branches);
}

internal sealed record ResultadosDaBuscaDeCommit(string Termo, bool Atualizar, IReadOnlyList<LinhaDaBuscaDeCommit> Linhas, IReadOnlyList<string> Avisos);

public partial class JanelaResultadosDaBuscaDeCommit : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.resultados-busca-commit";
    readonly JanelaDiff.Fabrica _diff;

    public JanelaResultadosDaBuscaDeCommit(ContextoDeJanela contexto, JanelaDiff.Fabrica diff) : base(contexto)
    {
        _diff = diff;
        InitializeComponent();
    }

    public void Receber(object? parametro)
    {
        if (parametro is not ResultadosDaBuscaDeCommit dados) return;
        ResumoDaBusca.Text = Textos.Formatar("BuscaCommitResumo", dados.Termo, Core.Plural.De(dados.Linhas.Count, "CommitsEncontrados"));
        EscopoDaBusca.Text = Textos.Ler(dados.Atualizar ? "BuscaCommitEscopoAtualizado" : "BuscaCommitEscopoLocal");
        Avisos.ItemsSource = dados.Avisos;
        PainelDeAvisos.Visibility = dados.Avisos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Resultados.ItemsSource = dados.Linhas;
    }

    void AoSelecionar(object sender, SelectionChangedEventArgs e) => VerDiff.IsEnabled = Resultados.SelectedItem is LinhaDaBuscaDeCommit;

    void AoVerDiff(object sender, RoutedEventArgs e) => AbrirDiff();

    void AoDuploClique(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(Resultados, origem) is DataGridRow)
            AbrirDiff();
    }

    void AoTeclar(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Resultados.SelectedItem is not LinhaDaBuscaDeCommit) return;
        e.Handled = true;
        AbrirDiff();
    }

    void AbrirDiff()
    {
        if (Resultados.SelectedItem is LinhaDaBuscaDeCommit linha)
            _diff.AbrirAsync(new(linha.Projeto.Caminho, Revisoes: new(linha.Commit.Hash)), this, modal: true).SemEsperar();
    }
}
