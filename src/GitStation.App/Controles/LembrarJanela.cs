using System.Runtime.InteropServices;
using System.Windows;
using GitStation.App.Modulos.JanelaPrincipal;

namespace GitStation.App.Controles;

/// <summary>Posição e tamanho (em DIPs) da janela no estado normal, e se ela estava maximizada ao fechar.</summary>
public sealed record PosicaoDeJanela(double Esquerda, double Topo, double Largura, double Altura, bool Maximizada = false)
{
    public Rect Retangulo => new(Esquerda, Topo, Largura, Altura);
}

/// <summary>
/// Reabre cada tipo de janela com o tamanho, a posição e a maximização de quando foi fechada (o histórico abria sempre
/// pequeno e o usuário maximizava toda vez). Guarda em <see cref="PreferenciasDaJanela.Janelas"/>, pela chave do tipo.
/// Janela que se ajusta ao conteúdo ou não redimensiona (diálogos) fica de fora. Com <see cref="JanelasForaDaTela"/> ligado
/// (testes e galerias) não lê nem grava: a posição de teste é -20000 e não pode parar na configuração real.
/// </summary>
public sealed class LembrarJanela(PreferenciasDaJanelaServico preferencias, Func<IReadOnlyList<Rect>>? areasDosMonitores = null)
{
    /// <summary>Trecho do topo da janela (barra de título) que precisa estar visível para a posição salva valer.</summary>
    const double AlturaDoTitulo = 32, VisivelMinimo = 64;

    readonly Func<IReadOnlyList<Rect>> _areas = areasDosMonitores ?? AreasDeTrabalho;

    /// <summary>
    /// Aplica a posição salva antes de mostrar (chamar depois do XAML, com a janela ainda sem handle) e grava ao fechar.
    /// Verdadeiro se a posição salva foi aplicada: quem abre a janela não deve mais centralizá-la.
    /// </summary>
    public bool Ligar(Window janela, string chave)
    {
        if (!Lembravel(janela) || JanelasForaDaTela.LigadoNaThread || JanelasForaDaTela.PedidoPeloAmbiente) return false;
        var aplicada = false;

        if (preferencias.Valor.Janelas?.GetValueOrDefault(chave) is { } salva
            && Posicionar(salva, _areas(), new Size(janela.MinWidth, janela.MinHeight)) is { } destino)
        {
            janela.WindowStartupLocation = WindowStartupLocation.Manual;
            (janela.Left, janela.Top, janela.Width, janela.Height) = (destino.Left, destino.Top, destino.Width, destino.Height);
            if (salva.Maximizada) janela.WindowState = WindowState.Maximized;
            aplicada = true;
        }

        var maximizadaAntes = janela.WindowState == WindowState.Maximized;
        janela.StateChanged += (_, _) =>
        {
            if (janela.WindowState != WindowState.Minimized) maximizadaAntes = janela.WindowState == WindowState.Maximized;
        };
        // No Closing: depois do Closed o handle já se foi e o RestoreBounds sai vazio. Fechar vetado só grava antes da hora.
        janela.Closing += (_, _) => Gravar(chave, Capturar(janela.RestoreBounds, janela.WindowState, maximizadaAntes));
        return aplicada;
    }

    void Gravar(string chave, PosicaoDeJanela? posicao)
    {
        if (posicao is null || JanelasForaDaTela.LigadoNaThread || !NaTela(posicao.Retangulo, _areas())) return;
        if (preferencias.Valor.Janelas?.GetValueOrDefault(chave) == posicao) return;
        preferencias.Alterar(p => p with
        {
            Janelas = new Dictionary<string, PosicaoDeJanela>(p.Janelas ?? new Dictionary<string, PosicaoDeJanela>()) { [chave] = posicao },
        });
    }

    /// <summary>Só janela redimensionável e de tamanho manual: diálogo que cresce com o conteúdo não tem tamanho a lembrar.</summary>
    internal static bool Lembravel(Window janela) =>
        janela.SizeToContent == SizeToContent.Manual && janela.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;

    /// <summary>O que gravar ao fechar. Minimizada volta como estava antes de minimizar; nunca grava minimizada.</summary>
    internal static PosicaoDeJanela? Capturar(Rect normal, WindowState estado, bool maximizadaAntesDeMinimizar)
    {
        if (normal.IsEmpty || !Valido(normal.Left) || !Valido(normal.Top) || !Valido(normal.Width) || !Valido(normal.Height)
            || normal.Width <= 0 || normal.Height <= 0) return null;
        var maximizada = estado == WindowState.Maximized || (estado == WindowState.Minimized && maximizadaAntesDeMinimizar);
        return new PosicaoDeJanela(Math.Round(normal.Left), Math.Round(normal.Top), Math.Round(normal.Width), Math.Round(normal.Height), maximizada);
    }

    /// <summary>
    /// Onde abrir: na posição salva, se a barra de título cai num monitor atual (o tamanho é limitado à área dele, sem
    /// passar do mínimo da janela); senão, centralizada no primeiro monitor (o principal). Sem monitores ou com valor
    /// inválido, nulo: fica a posição padrão da janela.
    /// </summary>
    internal static Rect? Posicionar(PosicaoDeJanela salva, IReadOnlyList<Rect> areas, Size minimo)
    {
        if (areas.Count == 0 || Capturar(salva.Retangulo, WindowState.Normal, false) is null) return null;
        var pedido = new Size(Math.Max(salva.Largura, minimo.Width), Math.Max(salva.Altura, minimo.Height));
        var monitor = MonitorDaBarra(new Rect(salva.Esquerda, salva.Topo, pedido.Width, pedido.Height), areas);
        var area = monitor ?? areas[0];
        var tamanho = new Size(Math.Min(pedido.Width, area.Width), Math.Min(pedido.Height, area.Height));
        if (monitor is null)
            return new Rect(area.Left + ((area.Width - tamanho.Width) / 2), area.Top + ((area.Height - tamanho.Height) / 2), tamanho.Width, tamanho.Height);
        var posicao = CabeNaTela.Posicionar(new Rect(salva.Esquerda, salva.Topo, tamanho.Width, tamanho.Height), area);
        return new Rect(posicao, tamanho);
    }

    /// <summary>Se a barra de título do retângulo aparece o bastante em algum monitor (dá para pegar e arrastar).</summary>
    internal static bool NaTela(Rect janela, IReadOnlyList<Rect> areas) => MonitorDaBarra(janela, areas) is not null;

    static Rect? MonitorDaBarra(Rect janela, IReadOnlyList<Rect> areas)
    {
        var barra = new Rect(janela.Left, janela.Top, janela.Width, Math.Min(AlturaDoTitulo, janela.Height));
        foreach (var area in areas)
        {
            var visivel = Rect.Intersect(barra, area);
            if (!visivel.IsEmpty && visivel.Width >= Math.Min(VisivelMinimo, barra.Width) && visivel.Height > 0) return area;
        }
        return null;
    }

    static bool Valido(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);

    /// <summary>Áreas de trabalho de todos os monitores, em DIPs do DPI do sistema, com o principal primeiro.</summary>
    static List<Rect> AreasDeTrabalho()
    {
        var escala = GetDpiForSystem() / 96.0;
        var areas = new List<Rect>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new InfoDoMonitor { Tamanho = Marshal.SizeOf<InfoDoMonitor>() };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            var a = info.AreaUtil;
            var area = new Rect(a.Esquerda / escala, a.Topo / escala, (a.Direita - a.Esquerda) / escala, (a.Base - a.Topo) / escala);
            if ((info.Flags & MonitorPrincipal) != 0) areas.Insert(0, area);
            else areas.Add(area);
            return true;
        }, 0);
        return areas;
    }

    const uint MonitorPrincipal = 1;

    [return: MarshalAs(UnmanagedType.Bool)]
    delegate bool AoMonitor(nint monitor, nint contexto, nint limites, nint dados);

    [StructLayout(LayoutKind.Sequential)]
    struct Limites
    {
        public int Esquerda, Topo, Direita, Base;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct InfoDoMonitor
    {
        public int Tamanho;
        public Limites Monitor, AreaUtil;
        public uint Flags;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EnumDisplayMonitors(nint contexto, nint recorte, AoMonitor retorno, nint dados);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetMonitorInfo(nint monitor, ref InfoDoMonitor info);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint GetDpiForSystem();
}
