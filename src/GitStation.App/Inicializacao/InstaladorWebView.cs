using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using GitStation.App.Localizacao;

namespace GitStation.App.Inicializacao;

internal static class InstaladorWebView
{
    const string Endereco = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    internal static async Task InstalarAsync(CancellationToken cancelar)
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-webview-");
        var exe = Path.Combine(pasta.FullName, "MicrosoftEdgeWebview2Setup.exe");
        try
        {
            using var cliente = new HttpClient { MaxResponseContentBufferSize = 16 * 1024 * 1024 };
            using var resposta = await cliente.GetAsync(Endereco, cancelar);
            resposta.EnsureSuccessStatusCode();
            var destino = resposta.RequestMessage?.RequestUri;
            if (destino?.Scheme != Uri.UriSchemeHttps || !destino.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Textos.Ler("WebViewAssinatura"));
            var bytes = await resposta.Content.ReadAsByteArrayAsync(cancelar);
            await File.WriteAllBytesAsync(exe, bytes, cancelar);
            using var protegido = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!await Task.Run(() => AssinadoPelaMicrosoft(exe), cancelar))
                throw new InvalidDataException(Textos.Ler("WebViewAssinatura"));
            cancelar.ThrowIfCancellationRequested();
            using var instalador = Process.Start(new ProcessStartInfo(exe, "/silent /install")
            {
                UseShellExecute = false, WorkingDirectory = pasta.FullName,
            }) ?? throw new InvalidOperationException(Textos.Ler("WebViewFalha"));
            await instalador.WaitForExitAsync(CancellationToken.None);
            if (instalador.ExitCode != 0)
                throw new InvalidOperationException(Textos.Formatar("WebViewCodigo", instalador.ExitCode));
        }
        finally
        {
            try { File.Delete(exe); pasta.Delete(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // WINTRUST_ACTION_GENERIC_VERIFY_V2 verifica o conteúdo assinado e a cadeia de confiança no Windows.
    internal static bool AssinadoPelaMicrosoft(string exe)
    {
        var acao = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var arquivo = new Arquivo { Tamanho = Marshal.SizeOf<Arquivo>(), Caminho = exe };
        var ponteiro = Marshal.AllocHGlobal(arquivo.Tamanho);
        try
        {
            Marshal.StructureToPtr(arquivo, ponteiro, false);
            var dados = new Verificacao { Tamanho = Marshal.SizeOf<Verificacao>(), Interface = 2, Escolha = 1, Arquivo = ponteiro };
            dados.Acao = 1; // WTD_STATEACTION_VERIFY
            try
            {
                return WinVerifyTrust(new IntPtr(-1), ref acao, ref dados) == 0 && EditorMicrosoft(dados.Estado);
            }
            finally
            {
                dados.Acao = 2; // WTD_STATEACTION_CLOSE
                _ = WinVerifyTrust(new IntPtr(-1), ref acao, ref dados);
            }
        }
        finally
        {
            Marshal.DestroyStructure<Arquivo>(ponteiro);
            Marshal.FreeHGlobal(ponteiro);
        }
    }

    static bool EditorMicrosoft(IntPtr estado)
    {
        var provedor = WTHelperProvDataFromStateData(estado);
        if (provedor == IntPtr.Zero) return false;
        var signatario = WTHelperGetProvSignerFromChain(provedor, 0, false, 0);
        if (signatario == IntPtr.Zero) return false;
        var dados = WTHelperGetProvCertFromChain(signatario, 0);
        if (dados == IntPtr.Zero) return false;
        // CRYPT_PROVIDER_CERT começa por cbStruct e o ponteiro alinhado pCert.
        using var certificado = new X509Certificate2(Marshal.ReadIntPtr(dados, IntPtr.Size));
        return certificado.GetNameInfo(X509NameType.SimpleName, false) == "Microsoft Corporation";
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr WTHelperProvDataFromStateData(IntPtr estado);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provedor, int indice, bool contraAssinatura, int indiceContra);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signatario, int indice);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Arquivo
    {
        public int Tamanho;
        public string Caminho;
        public IntPtr Handle, Assunto;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Verificacao
    {
        public int Tamanho;
        public IntPtr Politica, Cliente;
        public int Interface, Revogacao, Escolha;
        public IntPtr Arquivo;
        public int Acao;
        public IntPtr Estado, Url;
        public int Flags, Contexto;
        public IntPtr Assinatura;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int WinVerifyTrust(IntPtr janela, ref Guid acao, ref Verificacao dados);
}
