using System.Security.Cryptography;
using System.Text;

namespace GitStation.Core.Inicializacao;

/// <summary>
/// Nomes do mutex e do sinal "mostrar janela". Uma instância por pasta de dados.
/// Reabrir com a mesma pasta traz a janela existente. Outra pasta (<c>--dados</c>) abre uma instância própria.
/// </summary>
public static class IdentidadeDaInstancia
{
    public static string Nome(string pastaDeDados)
    {
        var normal = Path.GetFullPath(pastaDeDados).TrimEnd('\\', '/').ToLowerInvariant();
        return "GitStation_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normal)))[..16];
    }

    public static string NomeDoMutex(string pastaDeDados) => "Local\\" + Nome(pastaDeDados);

    public static string NomeDoSinal(string pastaDeDados) => "Local\\" + Nome(pastaDeDados) + "_mostrar";
}
