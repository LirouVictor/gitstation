using System.Windows.Media;
using static GitStation.App.Tema.DerivacaoDePaleta;
using GitStation.App.Localizacao;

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

/// <summary>Os temas do programa em pares claro/escuro, mais os privados que vierem de arquivo.</summary>
public sealed class CatalogoDeTemas : ICatalogoDeTemas
{
    public const string IdEscuro = "escuro";
    public const string IdClaro = "claro";
    public const string IdCafeEscuro = "cafe-escuro";
    public const string IdCafeClaro = "cafe-claro";

    readonly IReadOnlyList<DefinicaoDeTema> _base = MontarBase();
    IReadOnlyList<DefinicaoDeTema> _privados = [];

    public IReadOnlyList<DefinicaoDeTema> Todos => [.. _base, .. _privados];

    /// <summary>
    /// Ids de famílias que saíram do programa e a que ficou no lugar, do mesmo lado (claro/escuro). Um tema salvo
    /// (tema.json, backup importado, par de tema privado) com um desses ids abre na família nova, não no Escuro.
    /// </summary>
    public static IReadOnlyDictionary<string, string> IdsAntigos { get; } = new Dictionary<string, string>
    {
        ["verde-amarelo-escuro"] = "amarelo-escuro",
        ["verde-amarelo-claro"] = "amarelo-claro",
    };

    public DefinicaoDeTema? Buscar(string id) =>
        Todos.FirstOrDefault(t => t.Id == id) ?? (IdsAntigos.TryGetValue(id, out var novo) ? Buscar(novo) : null);

    public DefinicaoDeTema BuscarOuPadrao(string? id) => (id is null ? null : Buscar(id)) ?? Buscar(IdEscuro)!;

    public DefinicaoDeTema ParDe(DefinicaoDeTema tema) => Buscar(tema.Par) ?? Buscar(tema.Escuro ? IdClaro : IdEscuro)!;

    public IReadOnlyList<string> DefinirPrivados(IEnumerable<TemaPrivado> privados)
    {
        var aceitos = new List<DefinicaoDeTema>();
        var rejeitados = new List<string>();
        foreach (var privado in privados)
        {
            var repetido = _base.Concat(aceitos).Any(t => t.Id == privado.Id) || IdsAntigos.ContainsKey(privado.Id);
            var tema = repetido ? null : privado.Montar();
            if (tema is null) rejeitados.Add(privado.Id);
            else aceitos.Add(tema);
        }

        _privados = aceitos;
        return rejeitados;
    }

    // Famílias derivadas, uma por cor do logo (laranja #FE4401, amarelo #FDBC02, ciano #02B7B3, azul #0046AF do logo até a v0.2.2, roxo #733BB5), no
    // esquema do padrão: neutros puxados para a cor e, no claro, lateral escura tingida dela. Cada cor vem ajustada (mais escura
    // no claro, mais clara no escuro) para passar no contraste sobre o painel; o texto sobre ela é branco, menos no Amarelo (escuro).
    // Laranja e Amarelo têm neutros quase neutros e lateral de grafite quente: tingidos da cor, viravam bordô e amarelo sujo.
    // Os ids são os antigos (tema salvo do usuário): "grafite" virou a família Laranja.
    static DefinicaoDeTema[] MontarBase() =>
    [
        Novo("escuro", Textos.Ler("TemaEscuro"), "claro", true, PaletasBase.Escura),
        Novo("claro", Textos.Ler("TemaClaro"), "escuro", false, PaletasBase.Clara),
        Novo("solarized-escuro", Textos.Ler("TemaSolarizedEscuro"), "solarized-claro", true, PaletasBase.SolarizedEscura),
        Novo("solarized-claro", Textos.Ler("TemaSolarizedClaro"), "solarized-escuro", false, PaletasBase.SolarizedClara),
        Novo(IdCafeEscuro, Textos.Ler("TemaCafeEscuro"), IdCafeClaro, true, PaletasBase.CafeEscura),
        Novo(IdCafeClaro, Textos.Ler("TemaCafeClaro"), IdCafeEscuro, false, PaletasBase.CafeClara),
        Monocromatico(true),
        Monocromatico(false),
        Familia("azul-escuro", Textos.Ler("TemaAzulEscuro"), "azul-claro", true, (0, 34, 92), (0x2F, 0x7B, 0xEA), (0x4A, 0x8F, 0xF2), (0x6E, 0xA8, 0xFF)),
        Familia("azul-claro", Textos.Ler("TemaAzulClaro"), "azul-escuro", false, (204, 220, 246), (0x00, 0x46, 0xAF), (0x0A, 0x58, 0xCC), (0x1F, 0x5F, 0xD0)),
        Familia("esmeralda-escuro", Textos.Ler("TemaEsmeraldaEscuro"), "esmeralda-claro", true, (0, 70, 68), (0x00, 0x96, 0x8F), (0x00, 0xA8, 0xA3), (0x5C, 0xE0, 0xDA)),
        Familia("esmeralda-claro", Textos.Ler("TemaEsmeraldaClaro"), "esmeralda-escuro", false, (200, 238, 236), (0x00, 0x80, 0x7C), (0x00, 0x94, 0x90), (0x00, 0x70, 0x6C)),
        Familia("ameixa-escuro", Textos.Ler("TemaAmeixaEscuro"), "ameixa-claro", true, (48, 22, 82), (0x9B, 0x6B, 0xE0), (0xAC, 0x80, 0xEA), (0xC4, 0xA6, 0xFF)),
        Familia("ameixa-claro", Textos.Ler("TemaAmeixaClaro"), "ameixa-escuro", false, (230, 218, 246), (0x73, 0x3B, 0xB5), (0x82, 0x49, 0xC6), (0x5B, 0x2E, 0x99)),
        Familia("grafite-escuro", Textos.Ler("TemaLaranjaEscuro"), "grafite-claro", true, (38, 32, 29), (0xFE, 0x44, 0x01), (0xFF, 0x5C, 0x1F), (0xFF, 0xAA, 0x6E)),
        Familia("grafite-claro", Textos.Ler("TemaLaranjaClaro"), "grafite-escuro", false, (238, 234, 231), (0xEA, 0x47, 0x10), (0xF2, 0x56, 0x1C), (0xB4, 0x46, 0x0A), (0x1C, 0x1A, 0x19)),
        Familia("amarelo-escuro", Textos.Ler("TemaAmareloEscuro"), "amarelo-claro", true, (40, 37, 28), (0xF2, 0xB0, 0x00), (0xFF, 0xC2, 0x1A), (0xFF, 0xD3, 0x6B), textoEscuro: true),
        Familia("amarelo-claro", Textos.Ler("TemaAmareloClaro"), "amarelo-escuro", false, (240, 236, 224), (0xB8, 0x84, 0x00), (0xC9, 0x92, 0x00), (0x8A, 0x62, 0x00), (0x22, 0x20, 0x1A), textoEscuro: true),
    ];

    static DefinicaoDeTema Novo(string id, string nome, string par, bool escuro, IReadOnlyList<Color> cores) =>
        new(id, nome, par, escuro, Finalizar(cores, escuro));

    static DefinicaoDeTema Monocromatico(bool escuro)
    {
        var cores = Completar(escuro ? PaletasBase.NeutraEscura : PaletasBase.NeutraClara, escuro);
        cores[(int)PapelDeCor.Destaque] = Cinza(escuro ? 167 : 72);
        cores[(int)PapelDeCor.DestaqueHover] = Cinza(escuro ? 188 : 89);
        cores[(int)PapelDeCor.TextoSobreDestaque] = escuro ? Cinza(22) : Colors.White;
        if (!escuro) LateralEscura(cores, Cinza(72), Cinza(34));
        foreach (var papel in Enum.GetValues<PapelDeCor>())
        {
            if (papel is PapelDeCor.Verde or PapelDeCor.Amarelo or PapelDeCor.Laranja or PapelDeCor.Vermelho
                or PapelDeCor.Azul or PapelDeCor.MarcaAzul or PapelDeCor.MarcaRoxo) continue;
            var cor = cores[(int)papel];
            cores[(int)papel] = Cinza((byte)((cor.R + cor.G + cor.B) / 3));
        }
        cores[(int)PapelDeCor.TextoFraco] = Cinza(escuro ? 160 : 98);
        cores[(int)PapelDeCor.Painel] = Cinza(escuro ? 43 : 245);
        cores[(int)PapelDeCor.Fundo] = Cinza(escuro ? 31 : 239);
        cores[(int)PapelDeCor.GradeSel] = Cinza(escuro ? 88 : 204);
        cores[(int)PapelDeCor.SelNaLateral] = Cinza(89);
        cores[(int)PapelDeCor.GrupoWeb] = Cinza(132);
        cores[(int)PapelDeCor.GrupoFw] = Cinza(151);
        cores[(int)PapelDeCor.GrupoApp] = Cinza(115);
        cores[(int)PapelDeCor.GrupoTc] = Cinza(166);
        return escuro
            ? Novo("mono-escuro", Textos.Ler("TemaMonoEscuro"), "mono-claro", true, cores)
            : Novo("mono-claro", Textos.Ler("TemaMonoClaro"), "mono-escuro", false, cores);
    }

    static DefinicaoDeTema Familia(string id, string nome, string par, bool escuro,
        (byte, byte, byte) matiz, (byte, byte, byte) destaque, (byte, byte, byte) hover, (byte, byte, byte) azul,
        (byte, byte, byte)? lateral = null, bool textoEscuro = false)
    {
        var baseDaPaleta = escuro ? PaletasBase.NeutraEscura : PaletasBase.NeutraClara;
        var cores = Completar(Derivar(baseDaPaleta, escuro, Rgb(matiz), Rgb(destaque), Rgb(hover), Rgb(azul)), escuro);
        if (!escuro) LateralEscura(cores, Rgb(destaque), lateral is { } fundo ? Rgb(fundo) : null);
        if (textoEscuro) cores[(int)PapelDeCor.TextoSobreDestaque] = TextoEscuroSobreDestaque;
        return Novo(id, nome, par, escuro, cores);
    }

    static Color Cinza(int valor) => Color.FromRgb((byte)valor, (byte)valor, (byte)valor);

    static Color Rgb((byte R, byte G, byte B) c) => Color.FromRgb(c.R, c.G, c.B);
}
