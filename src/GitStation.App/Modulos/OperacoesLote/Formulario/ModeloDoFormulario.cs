namespace GitStation.App.Modulos.OperacoesLote.Formulario;

/// <summary>Um campo do formulário genérico dos diálogos de lote. A <c>Chave</c> identifica o valor na resposta.</summary>
public abstract record CampoDeFormulario(string Chave, string Rotulo);

/// <param name="Obrigatorio">Vazio impede confirmar.</param>
public sealed record CampoTexto(string Chave, string Rotulo, string Valor = "", bool VariasLinhas = false, bool Obrigatorio = false,
    string Dica = "", string Aviso = "")
    : CampoDeFormulario(Chave, Rotulo);

public sealed record CampoCaixa(string Chave, string Rotulo, bool Valor = false, string Ajuda = "", string? DependeDe = null) : CampoDeFormulario(Chave, Rotulo);

/// <summary>Lista editável de texto livre (combo): sugestões e valor digitado.</summary>
public sealed record CampoEscolha(string Chave, string Rotulo, IReadOnlyList<string> Opcoes, string Valor = "") : CampoDeFormulario(Chave, Rotulo);

/// <summary>Vários valores: digita com sugestões (como no checkout), Enter ou clique adiciona como chip; a resposta é a lista.</summary>
public sealed record CampoVarios(string Chave, string Rotulo, IReadOnlyList<string> Opcoes, IReadOnlyList<string> Valores, string Dica = "")
    : CampoDeFormulario(Chave, Rotulo);

/// <summary>Escolha fixa entre as opções (combo sem digitação).</summary>
public sealed record CampoOpcoes(string Chave, string Rotulo, IReadOnlyList<string> Opcoes, string Valor = "") : CampoDeFormulario(Chave, Rotulo);

/// <summary>Só leitura: linhas de informação (prévia por projeto, avisos).</summary>
public sealed record CampoInformacao(string Chave, string Rotulo, IReadOnlyList<string> Linhas,
    Action<System.Windows.Window, int>? AbrirLinha = null) : CampoDeFormulario(Chave, Rotulo);

public sealed record CampoPreviaDePush(IReadOnlyList<GitStation.Core.Operacoes.Push.PreviaDePush> Projetos)
    : CampoDeFormulario("previa", "Projetos");

/// <summary>Lista com uma caixa por item; a resposta devolve os ids dos marcados.</summary>
public sealed record CampoLista(string Chave, string Rotulo, IReadOnlyList<ItemMarcavel> Itens) : CampoDeFormulario(Chave, Rotulo);

public sealed record CampoArquivosLocais(
    IReadOnlyList<GitStation.App.Modulos.Diff.AlvoDeArquivoLocal> Arquivos,
    Func<Task<IReadOnlyList<GitStation.App.Modulos.Diff.AlvoDeArquivoLocal>>> Recarregar,
    Func<System.Windows.Window, GitStation.App.Modulos.Diff.AlvoDeArquivoLocal, string, Task> VerDiff,
    GitStation.App.Modulos.Diff.AcoesEmArquivosLocais Acoes,
    string ChaveDoEscopo,
    Func<GitStation.App.Modulos.Diff.AlvoDeArquivoLocal, string, bool> Inclui,
    Func<string, bool> PermiteAlterar,
    Func<string, string, ResumoDoCommit>? Resumir = null) : CampoDeFormulario("arquivos-locais", GitStation.App.Localizacao.Textos.Ler("FormPreviaArquivos"));

public sealed class ItemMarcavel(string id, string texto, bool marcado)
{
    public string Id { get; } = id;

    public string Texto { get; } = texto;

    public bool Marcado { get; set; } = marcado;
}

public sealed record PedidoDeFormulario(
    string Titulo, string Descricao, IReadOnlyList<CampoDeFormulario> Campos, string Confirmar = "OK", double Largura = 640, double Altura = 540);

/// <summary>O que o usuário preencheu, por chave de campo.</summary>
public sealed class RespostaDeFormulario
{
    public Dictionary<string, string> Textos { get; } = [];

    public Dictionary<string, bool> Caixas { get; } = [];

    public Dictionary<string, IReadOnlyList<string>> Marcados { get; } = [];

    public string Texto(string chave) => Textos.GetValueOrDefault(chave, "").Trim();

    public bool Caixa(string chave) => Caixas.GetValueOrDefault(chave);

    public IReadOnlyList<string> Lista(string chave) => Marcados.GetValueOrDefault(chave, []);
}
