using System.ComponentModel;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Diff.Conflito;

/// <summary>Comparação independente, para consultar enquanto se edita a resolução na janela dona.</summary>
public partial class JanelaAlteracoesDoCommit : FluentWindow
{
    internal JanelaAlteracoesDoCommit(string caminho, AlteracoesDoCommitEmConflito alteracoes, ServicoDoTemaDoEditor? tema, Window? dona)
    {
        InitializeComponent();
        Title = Barra.Title = $"{Textos.Ler("ConflitoAlteracoesDoCommit")} · {caminho}";
        CabeNaTela.Ligar(this);
        Icones.IconeDaJanela.Ligar(this);
        Diff.LigarTemaDoEditor(tema);
        Diff.BotaoMais.Visibility = Visibility.Collapsed;
        ServicoDeJanelas.CentralizarNaDona(this, dona);
        if (dona is not null)
        {
            dona.Closing += AoFecharDona;
            Closed += (_, _) => dona.Closing -= AoFecharDona;
        }
        Loaded += async (_, _) =>
        {
            var iniciou = await Diff.IniciarAsync();
            if (!IsLoaded) return;
            if (!iniciou)
            {
                Diff.Estado.Text = Textos.Ler("DiffSemWebView");
                return;
            }
            var modelo = await Task.Run(alteracoes.Comparar);
            if (!IsLoaded) return;
            Diff.Mostrar(new(caminho, modelo.Novo ? TipoAlteracao.Adicionado : TipoAlteracao.Modificado), modelo,
                rotulos: (Textos.Ler("ConflitoBaseCherryPick"), Textos.Ler("ConflitoCommitAplicado")));
        };
    }

    void AoFecharDona(object? sender, CancelEventArgs e)
    {
        if (!e.Cancel) Close();
    }
}
