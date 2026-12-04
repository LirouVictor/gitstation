using GitStation.App.Localizacao;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Wpf.Ui.Appearance;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// O WebView com o Monaco (<c>Monaco/diff.js</c>) e a troca de mensagens JSON com <c>tipo</c>. O que sai antes do
/// "pronto" fica na fila; das mensagens que trocam o conteúdo do editor só vale a última.
/// </summary>
internal sealed class PonteMonaco(Grid area, TextBlock estado, FrameworkElement dono)
{
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    static readonly string[] SoOUltimo = ["mostrar", "limpar", "conflito", "blame", "arquivo", "limparArquivo"];
    static readonly Dictionary<Key, int> PassosDaFonte = new()
    {
        [Key.Add] = 1, [Key.OemPlus] = 1, [Key.Subtract] = -1, [Key.OemMinus] = -1, [Key.D0] = 0, [Key.NumPad0] = 0,
    };
    readonly List<(string Tipo, string Json)> _fila = [];
    readonly List<KeyBinding> _atalhos = [];
    WebView2? _web;
    Window? _janela;
    bool _pronto;
    bool _visivel = true;
    Task<bool>? _iniciando;

    /// <summary>Mensagem vinda do JS (o "pronto" a ponte trata sozinha).</summary>
    internal event Action<string, JsonElement>? Recebeu;

    /// <summary>O editor carregou: hora de mandar tema e opções.</summary>
    internal event Action? Pronto;

    /// <summary>De onde vem o tema do editor. Sem ele (demo, testes), vale o GitStation sobre o Claro ou o Escuro do programa.</summary>
    internal ServicoDoTemaDoEditor? TemaDoEditor { get; set; }

    /// <summary>Abre o WebView (uma vez). Falso quando não há runtime ou arquivos: quem usa cai no diff clássico.</summary>
    internal Task<bool> IniciarAsync() => _iniciando ??= CriarAsync();

    async Task<bool> CriarAsync()
    {
        if (!AmbienteMonaco.ArquivosPresentes || AmbienteMonaco.VersaoDoRuntime() is null) return false;
        var web = new WebView2 { Visibility = Visibility.Hidden, DefaultBackgroundColor = System.Drawing.Color.Transparent };
        _web = web;
        MontarAreaDoEditor(web);
        estado.Text = Textos.Ler("DiffEditorAbrindo");
        try
        {
            await web.EnsureCoreWebView2Async(await AmbienteMonaco.ObterAsync());
            if (_web != web) return false;
            var core = web.CoreWebView2;
            var ajustes = core.Settings;
            ajustes.AreDefaultContextMenusEnabled = false;
            ajustes.AreDevToolsEnabled = false;
            ajustes.IsGeneralAutofillEnabled = false;
            ajustes.IsPasswordAutosaveEnabled = false;
            ajustes.AreHostObjectsAllowed = false;
            ajustes.IsStatusBarEnabled = false;
            ajustes.IsZoomControlEnabled = false;
            ajustes.AreBrowserAcceleratorKeysEnabled = false;
            core.SetVirtualHostNameToFolderMapping(AmbienteMonaco.Host, AmbienteMonaco.Pasta, CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, a) => a.Cancel = !string.Equals(a.Uri, AmbienteMonaco.Endereco, StringComparison.Ordinal);
            core.NewWindowRequested += (_, a) => a.Handled = true;
            core.WebMessageReceived += AoReceber;
            core.ProcessFailed += (_, _) => estado.Text = Textos.Ler("DiffEditorParou");
            await core.AddScriptToExecuteOnDocumentCreatedAsync(PrepararLocalizacao());
            if (_web != web) return false;
            ApplicationThemeManager.Changed += AoMudarTema;
            if (TemaDoEditor is { } tema) tema.Mudou += AoMudarTemaDoEditor;
            LigarEconomia(web);
            core.Navigate(AmbienteMonaco.Endereco);
            return true;
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or ArgumentException)
        {
            Fechar();
            return false;
        }
    }

    void MontarAreaDoEditor(WebView2 web)
    {
        area.Children.Add(web);

        _janela = Window.GetWindow(dono);
        AdicionarAtalho(Key.F, ModifierKeys.Control, BuscarNoConteudo);
        foreach (var (tecla, passo) in PassosDaFonte)
        {
            AdicionarAtalho(tecla, ModifierKeys.Control, () => AlterarFonte(passo));
            if (passo != 0) AdicionarAtalho(tecla, ModifierKeys.Control | ModifierKeys.Shift, () => AlterarFonte(passo));
        }
    }

    void AdicionarAtalho(Key tecla, ModifierKeys modificadores, Action executar)
    {
        var atalho = new KeyBinding(new RelayCommand(executar, () => _web?.IsVisible == true), tecla, modificadores);
        _atalhos.Add(atalho);
        _janela?.InputBindings.Add(atalho);
    }

    internal static int? PassoDoZoom(Key tecla, ModifierKeys modificadores) => modificadores switch
    {
        ModifierKeys.Control when PassosDaFonte.TryGetValue(tecla, out var passo) => passo,
        (ModifierKeys.Control | ModifierKeys.Shift) when PassosDaFonte.TryGetValue(tecla, out var passo) && passo != 0 => passo,
        _ => null,
    };

    void AlterarFonte(int passo) => Enviar("zoom", new { Passo = passo });

    /// <summary>
    /// Janela minimizada pede ao WebView2 para soltar memória (nível Low; volta ao normal ao restaurar). Cada janela de diff
    /// aberta custa ~150 MB além do navegador compartilhado; minimizada, boa parte disso volta para o Windows.
    /// </summary>
    void LigarEconomia(WebView2 web)
    {
        if (Window.GetWindow(dono) is not { } janela) return;
        void AoMudar(object? sender, EventArgs e)
        {
            if (web.CoreWebView2 is not { } core) return;
            core.MemoryUsageTargetLevel = janela.WindowState == WindowState.Minimized
                ? CoreWebView2MemoryUsageTargetLevel.Low
                : CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        janela.StateChanged += AoMudar;
        janela.Closed += (_, _) => janela.StateChanged -= AoMudar;
    }

    /// <summary>Dá o teclado ao editor (depois de um clique na barra WPF, o foco ficava no botão).</summary>
    internal void Focar() => _web?.Focus();

    internal void BuscarNoConteudo()
    {
        Focar();
        Enviar("buscarNoConteudo");
    }

    internal void DefinirVisibilidade(bool visivel)
    {
        _visivel = visivel;
        if (_web is { } web) web.Visibility = _pronto && visivel ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Roda um script na página e devolve o resultado em JSON (testes que conferem o que o Monaco desenhou).</summary>
    internal Task<string> AvaliarAsync(string script) =>
        _web?.CoreWebView2 is { } core ? core.ExecuteScriptAsync(script) : Task.FromResult("null");

    internal void Fechar()
    {
        ApplicationThemeManager.Changed -= AoMudarTema;
        if (TemaDoEditor is { } tema) tema.Mudou -= AoMudarTemaDoEditor;
        _pronto = false;
        _fila.Clear();
        if (_web is not { } web) return;
        _web = null;
        area.Children.Remove(web);
        foreach (var atalho in _atalhos) _janela?.InputBindings.Remove(atalho);
        _atalhos.Clear();
        _janela = null;
        web.Dispose();
    }

    internal void Enviar(string tipo, object? dados = null)
    {
        var json = SerializarMensagem(tipo, dados);
        if (_pronto && _web?.CoreWebView2 is { } core)
        {
            core.PostWebMessageAsJson(json);
            return;
        }
        if (SoOUltimo.Contains(tipo)) _fila.RemoveAll(m => SoOUltimo.Contains(m.Tipo));
        _fila.Add((tipo, json));
    }

    internal static string SerializarMensagem(string tipo, object? dados) => JsonSerializer.Serialize(new { tipo, dados }, Json);

    internal static string PrepararLocalizacao()
    {
        string[] chaves =
        [
            "MonacoComparacao", "MonacoAlturaComparacao", "MonacoRedimensionar", "MonacoBarraResultado", "MonacoResultado",
            "MonacoBlame", "MonacoCommitsPorTrecho", "MonacoHistoricoLinhas", "MonacoSomenteLeitura", "MonacoAcaoBlame",
            "MonacoConflito", "MonacoPendente", "MonacoEditadoAMao", "MonacoUsando", "MonacoVazio",
        ];
        var dados = new
        {
            Idioma = CultureInfo.CurrentUICulture.Name,
            Textos = chaves.ToDictionary(chave => chave, Textos.Ler, StringComparer.Ordinal),
        };
        return "globalThis.gitstationLocalizacao = " + JsonSerializer.Serialize(dados, Json) + ";";
    }

    void AoReceber(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != AmbienteMonaco.Endereco) return;
        using var documento = JsonDocument.Parse(e.WebMessageAsJson);
        var tipo = documento.RootElement.GetProperty("tipo").GetString() ?? "";
        if (tipo == "pronto") AoPronto();
        else Recebeu?.Invoke(tipo, documento.RootElement);
    }

    void AoPronto()
    {
        _pronto = true;
        estado.Text = "";
        DefinirVisibilidade(_visivel);
        EnviarTema();
        Pronto?.Invoke();
        foreach (var (_, json) in _fila) _web?.CoreWebView2.PostWebMessageAsJson(json);
        _fila.Clear();
    }

    // Sem o serviço, o claro/escuro do WPF UI decide; com ele, o serviço avisa (inclusive troca de família e de destaque).
    void AoMudarTema(ApplicationTheme tema, Color destaque)
    {
        if (TemaDoEditor is null) dono.Dispatcher.BeginInvoke(EnviarTema);
    }

    void AoMudarTemaDoEditor() => dono.Dispatcher.BeginInvoke(EnviarTema);

    void EnviarTema()
    {
        Enviar("tema", TemaDoEditor?.Atual() ?? TemaSemServico());
        Enviar("fonte", MensagemDeFonte(TemaDoEditor?.Fonte ?? FonteDoEditor.De(new PreferenciasDeAparencia())));
    }

    /// <summary>Família em CSS (cada nome entre aspas, alternativas e <c>monospace</c> no fim), tamanho e ligaduras.</summary>
    internal static object MensagemDeFonte(FonteDoEditor fonte) => new
    {
        familia = string.Join(", ", fonte.ComAlternativas().Select(f => $"'{f.Replace("'", "", StringComparison.Ordinal)}'").Append("monospace")),
        tamanho = fonte.Tamanho,
        ligaduras = fonte.Ligaduras,
        minimo = FonteDoEditor.TamanhoMinimo,
        maximo = FonteDoEditor.TamanhoMaximo,
    };

    static TemaMonaco TemaSemServico()
    {
        var claro = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Light;
        var app = new CatalogoDeTemas().BuscarOuPadrao(claro ? CatalogoDeTemas.IdClaro : CatalogoDeTemas.IdEscuro);
        return MontadorDoTemaMonaco.Montar(TemasDoEditor.Buscar(null).Paleta(app));
    }
}
