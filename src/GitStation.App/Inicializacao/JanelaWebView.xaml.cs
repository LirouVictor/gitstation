using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Configuracoes;
using GitStation.Core.Diff;

namespace GitStation.App.Inicializacao;

public partial class JanelaWebView : JanelaBase
{
    readonly Func<CancellationToken, Task> _instalar;
    readonly Func<string?> _versao;
    readonly PreferenciasDaJanelaServico _preferencias;

    internal JanelaWebView(ContextoDeJanela contexto, PreferenciasDaJanelaServico preferencias, Func<CancellationToken, Task> instalar, Func<string?> versao) : base(contexto)
    {
        InitializeComponent();
        _preferencias = preferencias;
        (_instalar, _versao) = (instalar, versao);
    }

    internal bool AbrirConfiguracoes { get; private set; }

    internal static bool Necessario(Func<string?> versao) => string.IsNullOrWhiteSpace(versao());

    internal static bool MostrarAviso(PreferenciasDaJanela preferencias, ConfiguracoesGerais config, Func<string?> versao) =>
        !preferencias.OcultarAvisoWebView && Necessario(versao) && FerramentasExternasDeDiff.Executavel(config) is null;

    void AoConfigurar(object sender, RoutedEventArgs e)
    {
        AbrirConfiguracoes = true;
        Close();
    }

    void AoContinuar(object sender, RoutedEventArgs e)
    {
        if (NaoMostrar.IsChecked == true)
        {
            var resultado = _preferencias.Alterar(p => p with { OcultarAvisoWebView = true });
            if (!resultado.EhOk)
            {
                Estado.Text = resultado.Erro.ToString();
                Estado.Visibility = Visibility.Visible;
                NaoMostrar.IsChecked = false;
                return;
            }
        }
        Close();
    }

    async void AoInstalar(object sender, RoutedEventArgs e)
    {
        if (!Opcoes.IsEnabled) return;
        using var fechando = new CancellationTokenSource();
        void AoFechar(object? origem, EventArgs args) => fechando.Cancel();
        Closed += AoFechar;
        var cancelar = fechando.Token;
        Opcoes.IsEnabled = false;
        Barra.Visibility = Estado.Visibility = Visibility.Visible;
        Estado.Text = Textos.Ler("WebViewInstalando");
        try
        {
            await _instalar(cancelar);
            if (cancelar.IsCancellationRequested) return;
            if (!Necessario(_versao)) { Close(); return; }
            Estado.Text = Textos.Ler("WebViewFalha");
        }
        catch (Exception ex)
        {
            if (cancelar.IsCancellationRequested) return;
            Estado.Text = Textos.Ler("WebViewFalha") + " " + ex.Message;
        }
        finally
        {
            Closed -= AoFechar;
            Barra.Visibility = Visibility.Collapsed;
            Opcoes.IsEnabled = true;
        }
    }
}
