using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using GitStation.Core.Armazenamento;
using GitStation.Core.Diff;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Wpf.Ui.Appearance;

namespace GitStation.App.Modulos.Diff;

public partial class JanelaDiff
{
    const string EnderecoMonaco = "https://monaco.gitstation.local/index.html";
    WebView2? _monaco;
    bool _monacoPronto;
    int _cargaMonaco;
    ConteudoMonaco? _conteudoMonaco;

    async void AoAlternarMonaco(object sender, RoutedEventArgs e)
    {
        bool ativo = UsarMonaco.IsChecked == true;
        ++_cargaMonaco;
        AreaMonaco.Visibility = ativo ? Visibility.Visible : Visibility.Collapsed;
        Painel.Visibility = ativo ? Visibility.Hidden : Visibility.Visible;
        if (ativo && _monaco is null) AbrirMonaco();
        if (Lista.Selecionado is { } arquivo) await MostrarArquivoAsync(arquivo);
        else if (ativo) MostrarEstadoMonaco("Selecione um arquivo para comparar.");
    }

    async void AbrirMonaco()
    {
        var pasta = Path.Combine(AppContext.BaseDirectory, "Monaco");
        if (!File.Exists(Path.Combine(pasta, "index.html")))
        {
            EstadoMonaco.Text = "Os arquivos do Monaco não estão disponíveis nesta instalação.";
            return;
        }

        var navegador = new WebView2 { Visibility = Visibility.Hidden };
        _monaco = navegador;
        AreaMonaco.Children.Add(navegador);
        EstadoMonaco.Text = "Iniciando Monaco…";
        try
        {
            var dados = Path.Combine(PastaDeDados.Padrao().Caminho, "WebView2");
            var ambiente = await CoreWebView2Environment.CreateAsync(userDataFolder: dados);
            if (_monaco != navegador) return;
            await navegador.EnsureCoreWebView2Async(ambiente);
            if (_monaco != navegador) return;
            var core = navegador.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.SetVirtualHostNameToFolderMapping("monaco.gitstation.local", pasta, CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, args) => args.Cancel = !string.Equals(args.Uri, EnderecoMonaco, StringComparison.Ordinal);
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.WebMessageReceived += (_, args) =>
            {
                if (args.Source != EnderecoMonaco || args.WebMessageAsJson != "\"pronto\"") return;
                _monacoPronto = true;
                EnviarAoMonaco();
                navegador.Visibility = Visibility.Visible;
            };
            core.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess) EstadoMonaco.Text = "Não foi possível carregar o Monaco.";
            };
            core.Navigate(EnderecoMonaco);
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or IOException)
        {
            if (_monaco != navegador) return;
            FecharMonaco();
            EstadoMonaco.Text = ex is WebView2RuntimeNotFoundException
                ? "Instale o Microsoft Edge WebView2 Runtime para usar o Monaco."
                : $"Não foi possível iniciar o Monaco. {ex.Message}";
        }
    }

    async Task MostrarArquivoAsync(ArquivoAlterado arquivo)
    {
        if (UsarMonaco.IsChecked != true)
        {
            await Painel.MostrarAsync(arquivo);
            return;
        }

        MostrarEstadoMonaco("Carregando comparação…");
        var carga = _cargaMonaco;
        if (arquivo.Tipo == TipoAlteracao.EmConflito)
        {
            MostrarEstadoMonaco("Abra o editor de conflitos para comparar este arquivo.");
            return;
        }
        var resultado = _revisoes is null
            ? await _servico.MontarLocalAsync(_repo, arquivo, _escopo)
            : await _servico.MontarRevisoesAsync(_repo, arquivo, _revisoes);
        if (carga != _cargaMonaco || !IsLoaded) return;
        _conteudoMonaco = resultado.EhOk
            ? ConteudoMonaco.De(arquivo.Caminho, resultado.Valor, carga, TemaClaro())
            : new(carga, arquivo.Caminho, "", "", resultado.Erro.ToString(), TemaClaro());
        EnviarAoMonaco();
    }

    void MostrarEstadoMonaco(string mensagem)
    {
        _conteudoMonaco = new(++_cargaMonaco, "", "", "", mensagem, TemaClaro());
        EnviarAoMonaco();
    }

    static bool TemaClaro() => ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Light;

    void EnviarAoMonaco()
    {
        if (_monacoPronto && _conteudoMonaco is { } dados)
            _monaco?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(dados));
    }

    void FecharMonaco()
    {
        _monacoPronto = false;
        ++_cargaMonaco;
        if (_monaco is not { } navegador) return;
        _monaco = null;
        AreaMonaco.Children.Remove(navegador);
        navegador.Dispose();
    }
}

internal sealed record ConteudoMonaco(int Carga, string Caminho, string Antes, string Depois, string? Mensagem, bool Claro)
{
    internal static ConteudoMonaco De(string caminho, ModeloDiff modelo, int carga, bool claro) =>
        modelo.Motivo == SemTexto.Nao
            ? new(carga, caminho, Texto(modelo.Esquerda), Texto(modelo.Direita), null, claro)
            : new(carga, caminho, "", "", "Use a visualização padrão para este arquivo.", claro);

    static string Texto(ArquivoTexto? arquivo) => arquivo is null ? "" : EdicaoDaPasta.Texto(arquivo);
}
