using GitStation.Core.Configuracoes;
using Microsoft.Win32;

namespace GitStation.Core.Diff;

/// <summary>Onde estão e como chamar o TortoiseGit e o WinMerge, para quem não usa o diff interno.</summary>
public static class FerramentasExternasDeDiff
{
    public static string Identificar(string caminho) => Path.GetFileName(caminho.Trim()).ToLowerInvariant() switch
    {
        "winmergeu.exe" or "winmerge.exe" => FerramentasDeDiff.WinMerge,
        "tortoisegitproc.exe" => FerramentasDeDiff.Tortoise,
        _ => FerramentasDeDiff.Personalizada,
    };

    // Mantém os identificadores usados pelo roteador e os caminhos de instalações anteriores.
    internal static ConfiguracoesGerais Detectar(ConfiguracoesGerais config)
    {
        if (config.Git.FerramentaDeDiff != FerramentasDeDiff.Personalizada) return config;
        var caminhos = config.Caminhos;
        var exe = caminhos.ExecutavelDiff;
        if (string.IsNullOrWhiteSpace(exe) || !Path.IsPathFullyQualified(exe)) return config;
        var tipo = Identificar(exe);
        if (tipo == FerramentasDeDiff.Personalizada) return config;
        return config with
        {
            Git = config.Git with { FerramentaDeDiff = tipo },
            Caminhos = tipo == FerramentasDeDiff.WinMerge
                ? caminhos with { WinMerge = exe }
                : caminhos with { TortoiseGit = Path.GetDirectoryName(exe)! },
        };
    }

    public static string? Executavel(ConfiguracoesGerais config) => config.Git.FerramentaDeDiff switch
    {
        FerramentasDeDiff.WinMerge => WinMergeExe(config.Caminhos.WinMerge),
        FerramentasDeDiff.Tortoise => TortoiseProc(config.Caminhos.TortoiseGit),
        FerramentasDeDiff.Personalizada when !string.IsNullOrWhiteSpace(config.Caminhos.ExecutavelDiff)
            && Worktrees.EditorDaPasta.Validar(config.Caminhos.ExecutavelDiff) is null => config.Caminhos.ExecutavelDiff,
        _ => null,
    };

    static readonly string[] PastasDeProgramas = ["ProgramW6432", "ProgramFiles", "ProgramFiles(x86)"];

    /// <summary>TortoiseGitProc.exe na pasta configurada ou nos lugares de costume; nulo se não achar.</summary>
    public static string? TortoiseProc(string pastaBinConfigurada)
    {
        var candidatas = new List<string>();
        if (pastaBinConfigurada.Trim().Length > 0) candidatas.Add(pastaBinConfigurada.Trim());
        candidatas.AddRange(PastasDeProgramas.Select(Environment.GetEnvironmentVariable).Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.Combine(p!, "TortoiseGit", "bin")));
        return candidatas.Select(p => Path.Combine(p, "TortoiseGitProc.exe")).FirstOrDefault(File.Exists);
    }

    /// <summary>WinMergeU.exe no caminho configurado, nas pastas padrão do instalador ou no registro; nulo se não achar.</summary>
    public static string? WinMergeExe(string caminhoConfigurado = "")
    {
        if (caminhoConfigurado.Trim().Length > 0 && File.Exists(caminhoConfigurado.Trim())) return caminhoConfigurado.Trim();
        var pastas = PastasDeProgramas.Select(Environment.GetEnvironmentVariable)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
        foreach (var pasta in pastas.Where(p => !string.IsNullOrEmpty(p)))
            if (Path.Combine(pasta!, "WinMerge", "WinMergeU.exe") is var exe && File.Exists(exe)) return exe;

        return OperatingSystem.IsWindows() ? NoRegistro(Registry.CurrentUser) ?? NoRegistro(Registry.LocalMachine) : null;
    }

    /// <summary>TortoiseGit: a janela "Verificar alterações" do projeto (lista também os arquivos novos).</summary>
    public static string ArgumentosDoTortoise(string repo) => $"/command:repostatus /path:\"{repo}\"";

    /// <summary>
    /// Valor de <c>difftool.gitstation-winmerge.cmd</c> (usado com <c>git difftool --dir-diff --tool=gitstation-winmerge HEAD</c>): compara o HEAD (staged e não staged), comparação de pastas recursiva; a esquerda
    /// (HEAD) é só leitura e o que for editado na direita volta para os arquivos do projeto quando o WinMerge fecha.
    /// </summary>
    public static string ComandoDoWinMerge(string exe, string? rotuloEsquerdo = null, string? rotuloDireito = null,
        bool direitaEditavel = true)
    {
        var caminho = exe.Replace('\\', '/');
        var somenteLeitura = direitaEditavel ? "-wl" : "-wl -wr";
        return $"\"{caminho}\" -e -u -r {somenteLeitura} -dl \"{rotuloEsquerdo ?? Mensagens.Ler("WinMergeHeadAtual")}\" -dr \"{rotuloDireito ?? Mensagens.Ler("WinMergeSeusArquivos")}\" \"$LOCAL\" \"$REMOTE\"";
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static string? NoRegistro(RegistryKey raiz)
    {
        try
        {
            using var chave = raiz.OpenSubKey(@"Software\Thingamahoochie\WinMerge");
            return chave?.GetValue("Executable") is string exe && File.Exists(exe) ? exe : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
