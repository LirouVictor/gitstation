using System.Text.Json.Serialization;

namespace GitStation.Core.Personalizacao;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModoDeTema { Sistema, Claro, Escuro }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Densidade { Confortavel, Compacta }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TamanhoDeFonte { Pequeno, Normal, Grande }

/// <summary>A: cartões separados (padrão). B: painel contínuo, sem molduras, com divisórias finas. C: compacto, sem molduras e com pouco respiro. D: cartões grandes e arredondados com borda na cor de destaque.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModeloDaBarra { A, B, C, D }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModeloDoCabecalhoDeProjetos { Padrao, EmUmaLinha }

/// <summary>
/// Tudo o que o usuário personaliza, em <c>aparencia.json</c>. <see cref="Modo"/> nulo = ainda não escolhido:
/// vale o lado (claro/escuro) do tema salvo em <c>tema.json</c>. <see cref="CorDeDestaque"/> nula = a do tema.
/// <see cref="Atalhos"/>: id do comando para o gesto escolhido; texto vazio = comando sem atalho.
/// </summary>
public sealed record PreferenciasDeAparencia
{
    public const string Nome = "aparencia";

    public ModoDeTema? Modo { get; init; }
    public string? IdiomaDaInterface { get; init; }

    public string? CorDeDestaque { get; init; }

    public Densidade Densidade { get; init; } = Densidade.Confortavel;

    public TamanhoDeFonte Fonte { get; init; } = TamanhoDeFonte.Normal;

    public ModeloDaBarra Barra { get; init; } = ModeloDaBarra.A;

    public ModeloDoCabecalhoDeProjetos CabecalhoDeProjetos { get; init; } = ModeloDoCabecalhoDeProjetos.Padrao;

    public bool ReduzirMovimento { get; init; }

    /// <summary>Barra lateral com as cores do centro. Desligado, o Claro do programa tem a lateral azul-marinho.</summary>
    public bool LateralClara { get; init; }

    /// <summary>A barra de ações sai do cabeçalho e flutua sobre o pé da grade, só com projetos marcados.</summary>
    public bool BarraDeAcoesFlutuante { get; init; }

    /// <summary>A grade agrupa os projetos pelos grupos da lateral, com cabeçalho recolhível por grupo.</summary>
    public bool AgruparProjetosPorGrupo { get; init; }

    /// <summary>Linha da grade em duas linhas: pasta sob o nome, branch com ícone e a coluna "Último commit".</summary>
    public bool LinhasDetalhadas { get; init; }

    /// <summary>A linha da grade ganha uma etiqueta com os outros grupos do projeto, além do principal (onde a grade agrupada o põe).</summary>
    public bool OutrosGruposNaLinha { get; init; }

    /// <summary>A Saída começa recolhida numa faixa com o resumo da última operação e o botão "Abrir log".</summary>
    public bool SaidaEmFaixa { get; init; }

    public bool PainelDeAtividades { get; init; }

    /// <summary>Uma busca só, no topo: digitar filtra a grade e lista os comandos que batem (no lugar da paleta Ctrl+K e da busca de projeto).</summary>
    public bool BuscaUnica { get; init; }

    /// <summary>Tema do editor no diff e no conflito (id da lista do App). Nulo ou desconhecido = "gitstation", que segue o tema do app.</summary>
    public string? TemaDoEditor { get; init; }

    /// <summary>Fonte do código no diff, no conflito e na prévia do Explorador. Nula = <see cref="FonteDoEditor.FamiliaPadrao"/>.</summary>
    public string? FamiliaDoEditor { get; init; }

    /// <summary>Tamanho da fonte do editor, em px (o Monaco e o WPF usam a mesma medida). Fora da faixa vale o limite mais próximo.</summary>
    public int TamanhoDoEditor { get; init; } = FonteDoEditor.TamanhoPadrao;

    /// <summary>Ligaduras da fonte (=&gt;, !=, ===) no editor, para fontes que as têm (Fira Code, Cascadia Code, JetBrains Mono).</summary>
    public bool LigadurasNoEditor { get; init; }

    public Dictionary<string, string> Atalhos { get; init; } = [];

    public IconesPersonalizados Icones { get; init; } = new();
}
