using GitStation.App.Controles;
using GitStation.App.Localizacao;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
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
    Action? _desligarEconomia;

    /// <summary>Mensagem vinda do JS (o "pronto" a ponte trata sozinha).</summary>
    internal event Action<string, JsonElement>? Recebeu;

    /// <summary>
    /// "calcularDiffSvn" (os dois lados inteiros do diff), entregue cru para o dono interpretar fora da thread da UI: com
    /// 100 mil linhas por lado, o JsonDocument e os dois string[] custavam ~90 ms de UI a cada edição ou troca de espaços.
    /// </summary>
    internal event Action<string>? PediuBlocos;

    /// <summary>O editor carregou: hora de mandar tema e opções.</summary>
    internal event Action? Pronto;

    /// <summary>O navegador ou a página caiu: quem espera resposta do JS precisa desistir.</summary>
    internal event Action? Caiu;

    /// <summary>Depois da queda nada mais chega ao editor; pedidos novos falham na hora.</summary>
    internal bool Parou { get; private set; }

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
            var ambiente = await AmbienteMonaco.ObterAsync();
            if (_web != web) return false;
            await web.EnsureCoreWebView2Async(ambiente);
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
            core.ProcessFailed += AoFalhar;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(PrepararLocalizacao());
            if (_web != web) return false;
            ApplicationThemeManager.Changed += AoMudarTema;
            if (TemaDoEditor is { } tema) tema.Mudou += AoMudarTemaDoEditor;
            LigarEconomia();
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
        if (_janela is JanelaBase janela) janela.DialogoAlterado += AtualizarVisibilidade;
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
    void LigarEconomia()
    {
        if (Window.GetWindow(dono) is not { } janela) return;
        void AoMudar(object? sender, EventArgs e)
        {
            var nivel = janela.WindowState == WindowState.Minimized
                ? CoreWebView2MemoryUsageTargetLevel.Low
                : CoreWebView2MemoryUsageTargetLevel.Normal;
            Tocar(core => core.MemoryUsageTargetLevel = nivel);
        }
        janela.StateChanged += AoMudar;
        janela.Closed += (_, _) => janela.StateChanged -= AoMudar;
        _desligarEconomia = () => janela.StateChanged -= AoMudar;
    }

    void DesligarEconomia()
    {
        _desligarEconomia?.Invoke();
        _desligarEconomia = null;
    }

    /// <summary>
    /// O navegador ou o renderizador da página saiu: o WebView morto ficava por cima e escondia o aviso. Quedas que o
    /// Chromium refaz sozinho (GPU, utilitários) e a página só lenta não mexem em nada.
    /// </summary>
    void AoFalhar(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        if (EditorParou(e.ProcessFailedKind)) Parar();
    }

    /// <summary>Esconde o WebView morto, mostra o aviso e faz desistir quem esperava resposta do JS.</summary>
    internal void Parar()
    {
        _pronto = false;
        Parou = true;
        _fila.Clear();
        DesligarEconomia();
        if (_web is { } web) web.Visibility = Visibility.Hidden;
        estado.Text = Textos.Ler("DiffEditorParou");
        Caiu?.Invoke();
    }

    internal static bool EditorParou(CoreWebView2ProcessFailedKind tipo) =>
        tipo is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited;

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
        AtualizarVisibilidade();
    }

    // O WebView2 é uma janela nativa. Preserve a visibilidade pedida pelo painel enquanto o diálogo WPF cobre a janela.
    void AtualizarVisibilidade()
    {
        if (_web is { } web)
            web.Visibility = _pronto && _visivel && _janela is not JanelaBase { DialogoAberto: not null }
                ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Roda um script na página e devolve o resultado em JSON (testes que conferem o que o Monaco desenhou).</summary>
    internal Task<string> AvaliarAsync(string script)
    {
        Task<string>? resultado = null;
        return
        Tocar(core => resultado = core.ExecuteScriptAsync(script)) ? resultado! : Task.FromResult("null");
    }

    internal void Fechar()
    {
        ApplicationThemeManager.Changed -= AoMudarTema;
        if (TemaDoEditor is { } tema) tema.Mudou -= AoMudarTemaDoEditor;
        _pronto = false;
        _fila.Clear();
        DesligarEconomia();
        // Quem ainda esperava resposta do JS desiste (o painel some e nada mais responderia).
        Parou = true;
        Caiu?.Invoke();
        if (_web is not { } web) return;
        _web = null;
        area.Children.Remove(web);
        foreach (var atalho in _atalhos) _janela?.InputBindings.Remove(atalho);
        _atalhos.Clear();
        if (_janela is JanelaBase janela) janela.DialogoAlterado -= AtualizarVisibilidade;
        _janela = null;
        web.Dispose();
    }

    internal void Enviar(string tipo, object? dados = null)
    {
        if (Parou) return;
        var json = SerializarMensagem(tipo, dados);
        if (_pronto)
        {
            Tocar(core => core.PostWebMessageAsJson(json));
            return;
        }
        if (SoOUltimo.Contains(tipo)) _fila.RemoveAll(m => SoOUltimo.Contains(m.Tipo));
        _fila.Add((tipo, json));
    }

    /// <summary>
    /// Todo uso do WebView2 depois de pronto passa por aqui. O navegador pode cair antes de o ProcessFailed chegar, e aí
    /// o acesso lança (InvalidOperationException, COMException, ObjectDisposedException): isso vira a mesma parada da
    /// queda, em vez de escapar para o erro global ou para o Salvar, que só espera <see cref="EditorParouException"/>.
    /// </summary>
    internal bool Tocar(Action<CoreWebView2> acao)
    {
        if (Parou || _web is not { } web) return false;
        try
        {
            // O próprio CoreWebView2 já pode lançar (controle descartado).
            if (web.CoreWebView2 is not { } core) return false;
            acao(core);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            Parar();
            return false;
        }
    }

    internal static string SerializarMensagem(string tipo, object? dados) => JsonSerializer.Serialize(new { tipo, dados }, Json);

    /// <summary>Todas as chaves "Monaco*" dos recursos, no idioma da tela: texto novo na página só precisa da chave no .resx.</summary>
    internal static string PrepararLocalizacao()
    {
        var dados = new
        {
            Idioma = CultureInfo.CurrentUICulture.Name,
            Textos = Textos.ChavesComPrefixo("Monaco").ToDictionary(chave => chave, Textos.Ler, StringComparer.Ordinal),
        };
        return "globalThis.gitstationLocalizacao = " + JsonSerializer.Serialize(dados, Json) + ";";
    }

    void AoReceber(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != AmbienteMonaco.Endereco) return;
        var json = e.WebMessageAsJson;
        if (PediuBlocos is { } pediuBlocos && EhPedidoDeBlocos(json))
        {
            pediuBlocos(json);
            return;
        }
        using var documento = JsonDocument.Parse(json);
        var tipo = documento.RootElement.GetProperty("tipo").GetString() ?? "";
        if (tipo == "pronto") AoPronto();
        else Recebeu?.Invoke(tipo, documento.RootElement);
    }

    // O diff-svn.js monta o objeto com "tipo" primeiro e o WebView2 preserva a ordem. Outro formato cai no caminho comum.
    internal static bool EhPedidoDeBlocos(string json) => json.StartsWith("{\"tipo\":\"calcularDiffSvn\"", StringComparison.Ordinal);

    void AoPronto()
    {
        _pronto = true;
        estado.Text = "";
        DefinirVisibilidade(_visivel);
        EnviarTema();
        Pronto?.Invoke();
        var fila = _fila.ToList();
        _fila.Clear();
        foreach (var (_, json) in fila)
            if (!Tocar(core => core.PostWebMessageAsJson(json))) break;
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

    static TemaMonaco TemaSemServico() => MontadorDoTemaMonaco.Montar(ServicoDoTemaDoEditor.PaletaPadrao());
}
