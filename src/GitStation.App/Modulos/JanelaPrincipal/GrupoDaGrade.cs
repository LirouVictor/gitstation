using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Controles;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Cabeçalho de um grupo na grade agrupada (opção "Agrupar projetos por grupo"): a mesma instância é a chave do
/// agrupamento, então a tela lê nome, cor e resumo direto do <c>CollectionViewGroup.Name</c>.
/// </summary>
public sealed partial class GrupoDaGrade(string id, string nome, TomDeCor tom, int ordem) : ObservableObject
{
    [ObservableProperty]
    bool _expandido = true;

    [ObservableProperty]
    string _resumo = "";

    public string Id { get; } = id;

    public string Nome { get; } = nome;

    public TomDeCor Tom { get; } = tom;

    /// <summary>Posição do grupo na lateral: a grade mostra os grupos nessa ordem.</summary>
    public int Ordem { get; } = ordem;

    public int Visiveis { get; private set; }

    /// <summary>"3 projetos · 1 com alterações" (sem a segunda parte quando nenhum tem alteração).</summary>
    public void Contar(int visiveis, int comAlteracoes)
    {
        Visiveis = visiveis;
        var projetos = visiveis == 1 ? Textos.Ler("GrupoUmProjeto") : Textos.Formatar("GrupoProjetos", visiveis);
        Resumo = comAlteracoes > 0 ? $"{projetos} · {Textos.Formatar("GrupoComAlteracoes", comAlteracoes)}" : projetos;
    }

    public override string ToString() => Nome;
}
