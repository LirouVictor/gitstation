using System.Windows.Media;
using static GitStation.App.Tema.DerivacaoDePaleta;

namespace GitStation.App.Tema;

public interface ICatalogoDeTemas
{
    /// <summary>Temas do programa seguidos dos privados carregados.</summary>
    IReadOnlyList<DefinicaoDeTema> Todos { get; }

    DefinicaoDeTema? Buscar(string id);

    /// <summary>O par claro/escuro; sem par válido, o Claro ou o Escuro do programa.</summary>
    DefinicaoDeTema ParDe(DefinicaoDeTema tema);

    /// <summary>O tema pedido; se não existe (privado sem acesso), o Escuro.</summary>
    DefinicaoDeTema BuscarOuPadrao(string? id);

    /// <summary>Troca os temas privados. Entradas inválidas ficam de fora e voltam na lista de rejeitadas.</summary>
    IReadOnlyList<string> DefinirPrivados(IEnumerable<TemaPrivado> privados);
}

/// <summary>Os 12 temas do programa (6 pares: o do GitStation e as famílias de cor do logo), mais os privados que vierem de arquivo.</summary>
public sealed class CatalogoDeTemas : ICatalogoDeTemas
{
    public const string IdEscuro = "escuro";
    public const string IdClaro = "claro";

    readonly IReadOnlyList<DefinicaoDeTema> _base = MontarBase();
    IReadOnlyList<DefinicaoDeTema> _privados = [];

    public IReadOnlyList<DefinicaoDeTema> Todos => [.. _base, .. _privados];

    public DefinicaoDeTema? Buscar(string id) => Todos.FirstOrDefault(t => t.Id == id);

    public DefinicaoDeTema BuscarOuPadrao(string? id) => (id is null ? null : Buscar(id)) ?? Buscar(IdEscuro)!;

    public DefinicaoDeTema ParDe(DefinicaoDeTema tema) => Buscar(tema.Par) ?? Buscar(tema.Escuro ? IdClaro : IdEscuro)!;

    public IReadOnlyList<string> DefinirPrivados(IEnumerable<TemaPrivado> privados)
    {
        var aceitos = new List<DefinicaoDeTema>();
        var rejeitados = new List<string>();
        foreach (var privado in privados)
        {
            var repetido = _base.Concat(aceitos).Any(t => t.Id == privado.Id);
            var tema = repetido ? null : privado.Montar();
            if (tema is null) rejeitados.Add(privado.Id);
            else aceitos.Add(tema);
        }

        _privados = aceitos;
        return rejeitados;
    }

    // Famílias derivadas, uma por cor do logo (laranja #FE4401, ciano #02B7B3, azul #0046AF, roxo #733BB5; o amarelo #FDBC02
    // fica nos detalhes do Nacional), no esquema do padrão: neutros puxados para a cor e, no claro, lateral escura tingida dela.
    // Cada cor vem ajustada: mais escura no claro e mais clara no escuro, para passar no contraste sobre o painel e com texto branco.
    // Os ids são os antigos (tema salvo do usuário): "grafite" virou a família Laranja.
    static DefinicaoDeTema[] MontarBase() =>
    [
        Novo("escuro", "Escuro", "claro", true, PaletasBase.Escura),
        Novo("claro", "Claro", "escuro", false, PaletasBase.Clara),
        Familia("azul-escuro", "Azul escuro", "azul-claro", true, (0, 34, 92), (0x2F, 0x7B, 0xEA), (0x4A, 0x8F, 0xF2), (0x6E, 0xA8, 0xFF)),
        Familia("azul-claro", "Azul claro", "azul-escuro", false, (204, 220, 246), (0x00, 0x46, 0xAF), (0x0A, 0x58, 0xCC), (0x1F, 0x5F, 0xD0)),
        Familia("esmeralda-escuro", "Esmeralda escuro", "esmeralda-claro", true, (0, 70, 68), (0x00, 0x96, 0x8F), (0x00, 0xA8, 0xA3), (0x5C, 0xE0, 0xDA)),
        Familia("esmeralda-claro", "Esmeralda claro", "esmeralda-escuro", false, (200, 238, 236), (0x00, 0x80, 0x7C), (0x00, 0x94, 0x90), (0x00, 0x70, 0x6C)),
        Familia("ameixa-escuro", "Ameixa escuro", "ameixa-claro", true, (48, 22, 82), (0x9B, 0x6B, 0xE0), (0xAC, 0x80, 0xEA), (0xC4, 0xA6, 0xFF)),
        Familia("ameixa-claro", "Ameixa claro", "ameixa-escuro", false, (230, 218, 246), (0x73, 0x3B, 0xB5), (0x82, 0x49, 0xC6), (0x5B, 0x2E, 0x99)),
        Familia("grafite-escuro", "Laranja escuro", "grafite-claro", true, (56, 26, 12), (0xF2, 0x5A, 0x1E), (0xFF, 0x6E, 0x33), (0xFF, 0xAA, 0x6E)),
        Familia("grafite-claro", "Laranja claro", "grafite-escuro", false, (246, 230, 220), (0xD6, 0x3A, 0x00), (0xE8, 0x45, 0x06), (0xB4, 0x46, 0x0A)),
        // Destaque no verde; detalhes (informação, grupo WEB) no amarelo do logo.
        Familia("verde-amarelo-escuro", "Nacional escuro", "verde-amarelo-claro", true, (0, 52, 26), (0, 150, 60), (0, 172, 72), (0xFD, 0xBC, 0x02), "bandeira"),
        Familia("verde-amarelo-claro", "Nacional claro", "verde-amarelo-escuro", false, (226, 244, 222), (0, 140, 56), (0, 160, 66), (0x96, 0x6C, 0x00), "bandeira"),
    ];

    static DefinicaoDeTema Novo(string id, string nome, string par, bool escuro, IReadOnlyList<Color> cores, string? emblema = null) =>
        new(id, nome, par, escuro, Finalizar(cores, escuro), emblema);

    static DefinicaoDeTema Familia(string id, string nome, string par, bool escuro,
        (byte, byte, byte) matiz, (byte, byte, byte) destaque, (byte, byte, byte) hover, (byte, byte, byte) azul, string? emblema = null)
    {
        var baseDaPaleta = escuro ? PaletasBase.NeutraEscura : PaletasBase.NeutraClara;
        var cores = Completar(Derivar(baseDaPaleta, escuro, Rgb(matiz), Rgb(destaque), Rgb(hover), Rgb(azul)), escuro);
        if (!escuro) LateralEscura(cores, Rgb(destaque));
        return Novo(id, nome, par, escuro, cores, emblema);
    }

    static Color Rgb((byte R, byte G, byte B) c) => Color.FromRgb(c.R, c.G, c.B);
}
