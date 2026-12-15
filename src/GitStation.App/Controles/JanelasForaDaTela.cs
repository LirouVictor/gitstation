using System.Runtime.InteropServices;

namespace GitStation.App.Controles;

/// <summary>
/// Testes e galerias automáticas abrem janelas reais. Ligado numa thread, toda janela de nível superior criada nela fica fora da
/// área visível (de todos os monitores) e não toma o foco de outro programa: quem usa a máquina não vê janela piscando nem perde
/// o que digitava. Vale para qualquer janela, inclusive as criadas com <c>new Window()</c> e as que se reposicionam sozinhas
/// (<see cref="CabeNaTela"/>, CenterOwner, posição salva), porque age no Win32: ganchos CBT e CallWndProcRet da thread. Subclasse
/// da janela não servia: o WPF troca o procedimento da janela depois de criada e a subclasse se perdia.
/// O app normal não liga: só o host de testes (<c>WpfDeTeste</c>), as galerias automáticas e quem definir
/// <see cref="Variavel"/>=1.
/// </summary>
internal static class JanelasForaDaTela
{
    public const string Variavel = "GITSTATION_JANELAS_FORA_DA_TELA";

    /// <summary>Coordenada (em pixels da tela) para onde vão as janelas: além de qualquer arranjo de monitores.</summary>
    public const int Posicao = -20000;

    const int GanchoCbt = 5, GanchoDeMensagens = 12, CriandoJanela = 3, AtivandoJanela = 5, Estilo = -16;
    const int EstiloFilha = 0x40000000;
    const uint Movida = 0x0047, SemTamanhoOrdemOuAtivar = 0x0001 | 0x0004 | 0x0010;

    static readonly ProcedimentoDoGancho _gancho = AoEventoCbt;
    static readonly ProcedimentoDoGancho _mensagens = AoMensagem;

    [ThreadStatic]
    static nint _ganchoDaThread;

    [ThreadStatic]
    static nint _ganchoDeMensagens;

    [ThreadStatic]
    static bool _corrigindo;

    /// <summary>Pedido pelo ambiente (<see cref="Variavel"/>=1): o app inteiro abre fora da tela, para capturas.</summary>
    public static bool PedidoPeloAmbiente => Environment.GetEnvironmentVariable(Variavel) == "1";

    /// <summary>Desligado só com <see cref="Variavel"/>=0, para ver as janelas ao depurar um teste.</summary>
    public static bool DesligadoPeloAmbiente => Environment.GetEnvironmentVariable(Variavel) == "0";

    public static bool LigadoNaThread => _ganchoDaThread != 0;

    /// <summary>Liga na thread atual, a que cria as janelas (o dispatcher). Chamar de novo não faz nada.</summary>
    public static void Ligar()
    {
        if (_ganchoDaThread != 0) return;
        _ganchoDaThread = SetWindowsHookExW(GanchoCbt, _gancho, 0, GetCurrentThreadId());
        _ganchoDeMensagens = SetWindowsHookExW(GanchoDeMensagens, _mensagens, 0, GetCurrentThreadId());
        // Gancho vivo enquanto o runtime encerra: o Windows chamava o delegate ao destruir as janelas na saída e o processo
        // caía com fail fast (0xC0000602) no fim da galeria. Solta antes, quando o dispatcher começa a parar.
        System.Windows.Threading.Dispatcher.CurrentDispatcher.ShutdownStarted += (_, _) => Desligar();
    }

    /// <summary>Solta os ganchos da thread atual.</summary>
    public static void Desligar()
    {
        if (_ganchoDaThread != 0) UnhookWindowsHookEx(_ganchoDaThread);
        if (_ganchoDeMensagens != 0) UnhookWindowsHookEx(_ganchoDeMensagens);
        (_ganchoDaThread, _ganchoDeMensagens) = (0, 0);
    }

    static nint AoEventoCbt(int codigo, nint parametro, nint dados)
    {
        if (codigo == CriandoJanela)
        {
            var criacao = Marshal.PtrToStructure<CriacaoCbt>(dados);
            var estrutura = Marshal.PtrToStructure<EstruturaDeCriacao>(criacao.Estrutura);
            if ((estrutura.Estilo & EstiloFilha) == 0)
            {
                (estrutura.X, estrutura.Y) = (Posicao, Posicao);
                Marshal.StructureToPtr(estrutura, criacao.Estrutura, fDeleteOld: false);
            }
        }
        // Ativar uma janela daqui tiraria o foco do programa que a pessoa está usando.
        else if (codigo == AtivandoJanela && DeOutroProcesso(GetForegroundWindow())) return 1;

        return CallNextHookEx(0, codigo, parametro, dados);
    }

    // Qualquer janela de nível superior que acabou de se mover para dentro de algum monitor volta para fora, com o mesmo tamanho.
    // Depois do movimento (WM_WINDOWPOSCHANGED) porque o gancho não pode mudar a mensagem antes; a correção acontece dentro da
    // mesma chamada, antes de a janela pintar.
    static nint AoMensagem(int codigo, nint parametro, nint dados)
    {
        var mensagem = Marshal.PtrToStructure<MensagemDevolvida>(dados);
        if (codigo >= 0 && mensagem.Mensagem == Movida && !_corrigindo && (GetWindowLongW(mensagem.Janela, Estilo) & EstiloFilha) == 0
            && NaTela(mensagem.Janela))
        {
            _corrigindo = true;
            try { SetWindowPos(mensagem.Janela, 0, Posicao, Posicao, 0, 0, SemTamanhoOrdemOuAtivar); }
            finally { _corrigindo = false; }
        }

        return CallNextHookEx(0, codigo, parametro, dados);
    }

    /// <summary>A janela (pelos limites reais no Win32, não pelo Left/Top do WPF) encosta em algum monitor?</summary>
    internal static bool NaTela(nint janela) =>
        GetWindowRect(janela, out var r) && Visivel(r.Esquerda, r.Topo, r.Direita - r.Esquerda, r.Base - r.Topo);

    /// <summary>O retângulo (pixels da tela) encosta em algum monitor? Usa a área virtual, que cobre todos.</summary>
    internal static bool Visivel(int x, int y, int largura, int altura)
    {
        var (esquerda, topo) = (GetSystemMetrics(76), GetSystemMetrics(77));
        var (direita, baixo) = (esquerda + GetSystemMetrics(78), topo + GetSystemMetrics(79));
        return x < direita && x + Math.Max(largura, 1) > esquerda && y < baixo && y + Math.Max(altura, 1) > topo;
    }

    // Sem janela em primeiro plano (tela bloqueada, foco na área de trabalho) também não ativa: o resultado não pode depender
    // de onde a pessoa está.
    static bool DeOutroProcesso(nint janela)
    {
        if (janela == 0) return true;
        return GetWindowThreadProcessId(janela, out var processo) != 0 && processo != (uint)Environment.ProcessId;
    }

    delegate nint ProcedimentoDoGancho(int codigo, nint parametro, nint dados);


    [StructLayout(LayoutKind.Sequential)]
    struct CriacaoCbt
    {
        public nint Estrutura;
        public nint InserirDepois;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct EstruturaDeCriacao
    {
        public nint Parametros, Instancia, Menu, Dona;
        public int Altura, Largura, Y, X, Estilo;
        public nint Nome, Classe;
        public uint EstiloEstendido;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Retangulo
    {
        public int Esquerda, Topo, Direita, Base;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MensagemDevolvida
    {
        public nint Resultado, Dados, Parametro;
        public uint Mensagem;
        public nint Janela;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern nint SetWindowsHookExW(int tipo, ProcedimentoDoGancho procedimento, nint modulo, uint thread);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern nint CallNextHookEx(nint gancho, int codigo, nint parametro, nint dados);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint GetWindowThreadProcessId(nint janela, out uint processo);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int GetSystemMetrics(int indice);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int GetWindowLongW(nint janela, int indice);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetWindowRect(nint janela, out Retangulo retangulo);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWindowPos(nint janela, nint ordem, int x, int y, int largura, int altura, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnhookWindowsHookEx(nint gancho);
}
