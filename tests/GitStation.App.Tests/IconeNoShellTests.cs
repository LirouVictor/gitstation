using System.IO;
using GitStation.App.Inicializacao;

namespace GitStation.App.Tests;

public sealed class IconeNoShellTests : IDisposable
{
    readonly string _pasta = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mgs" + Guid.NewGuid().ToString("N")[..6])).FullName;

    public void Dispose() => Directory.Delete(_pasta, true);

    [Fact]
    public void Avisa_o_exe_os_atalhos_que_existem_e_por_ultimo_o_cache_de_icones()
    {
        var menu = Directory.CreateDirectory(Path.Combine(_pasta, "menu")).FullName;
        var mesa = Directory.CreateDirectory(Path.Combine(_pasta, "mesa")).FullName;
        File.WriteAllText(Path.Combine(menu, "GitStation.lnk"), "");
        var avisos = new List<(int Evento, string? Caminho)>();

        IconeNoShell.Atualizar((e, c) => avisos.Add((e, c)), @"C:\App\current\GitStation.exe", menu, mesa);

        avisos.Select(a => a.Caminho).Should().Equal(@"C:\App\current\GitStation.exe", Path.Combine(menu, "GitStation.lnk"), null);
        avisos[^1].Evento.Should().Be(0x08000000, "SHCNE_ASSOCCHANGED faz o Explorer descartar o cache de ícones");
    }
}
