using GitStation.Core.Localizacao;

namespace GitStation.Core;

/// <summary>
/// Contagem com a palavra concordando: "1 arquivo", "3 arquivos" / "1 file", "3 files". Cada idioma tem as duas formas em
/// <c>Mensagens.resx</c>: <c>&lt;chave&gt;_Um</c> e <c>&lt;chave&gt;_Outros</c>, com <c>{0}</c> no lugar da quantidade.
/// </summary>
public static class Plural
{
    public static string De(int quantidade, string chave) =>
        Mensagens.Formatar(quantidade == 1 ? chave + "_Um" : chave + "_Outros", quantidade);
}
