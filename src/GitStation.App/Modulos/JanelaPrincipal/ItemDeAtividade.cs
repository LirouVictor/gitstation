using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Uma linha da seção Atividade da lateral: ícone pelo resultado, "Fetch em 3 projetos" e "2 ok · 1 aviso · há 4 min".</summary>
public sealed partial class ItemDeAtividade(RegistroDeAtividade registro) : ObservableObject
{
    [ObservableProperty]
    string _detalhe = "";

    public RegistroDeAtividade Registro { get; } = registro;

    public string Titulo { get; } = ApresentacaoDaAtividade.Titulo(registro);

    public SituacaoDaAtividade Situacao => Registro.Situacao;

    public void Atualizar(DateTimeOffset agora) => Detalhe = ApresentacaoDaAtividade.Detalhe(Registro, agora);
}
