using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.Core.Configuracoes;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Configuracoes;

public sealed record DestinoDeCheckout(string Id, string Nome, bool EhProjeto)
{
    internal bool MesmoDestino(DestinoDeCheckout outro) =>
        EhProjeto == outro.EhProjeto && Id.Equals(outro.Id, StringComparison.OrdinalIgnoreCase);

    internal static DestinoDeCheckout? Salvo(AlinhamentoDeGrupo regra)
    {
        if (!string.IsNullOrWhiteSpace(regra.ProjetoDestino))
            return new(regra.ProjetoDestino, Textos.Formatar("RegraProjetoIndisponivel", Path.GetFileName(regra.ProjetoDestino), regra.ProjetoDestino), true);
        return string.IsNullOrWhiteSpace(regra.GrupoDestino) ? null
            : new(regra.GrupoDestino, Textos.Formatar("RegraGrupoIndisponivel", regra.GrupoDestino), false);
    }
}

/// <summary>Uma regra de checkout em edição: só texto e escolhas da tela. Validar e gravar é com o Core.</summary>
public sealed partial class AlinhamentoEditavel : ObservableObject
{
    [ObservableProperty]
    string _nome = "";

    [ObservableProperty]
    string _origens = "";

    [ObservableProperty]
    string _xml = "pom.xml";

    [ObservableProperty]
    string _propriedade = "properties/version";

    [ObservableProperty]
    DestinoDeCheckout? _destino;

    public static AlinhamentoEditavel De(AlinhamentoDeGrupo regra) => new()
    {
        Nome = regra.Nome,
        Origens = string.Join(Environment.NewLine, regra.Origens),
        Xml = regra.ArquivoXml,
        Propriedade = regra.Propriedade,
        Destino = DestinoDeCheckout.Salvo(regra),
    };

    public AlinhamentoDeGrupo Montar() => new()
    {
        Nome = Nome.Trim(),
        Origens = Origens.Replace("\r", "").Split(['\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        ArquivoXml = Xml.Trim(),
        Propriedade = Propriedade.Trim(),
        GrupoDestino = Destino is { EhProjeto: false } grupo ? grupo.Id : "",
        ProjetoDestino = Destino is { EhProjeto: true } projeto ? projeto.Id : "",
    };
}

/// <summary>Seção "Regras de checkout": o interruptor geral e a lista de regras (adicionar, remover, editar).</summary>
public sealed partial class RegrasDeCheckoutViewModel : ObservableObject
{
    [ObservableProperty]
    bool _ligada;

    public ObservableCollection<AlinhamentoEditavel> Regras { get; } = [];

    public IReadOnlyList<DestinoDeCheckout> Destinos { get; private set; } = [];

    public void Carregar(RegraDeCheckout regra, IReadOnlyList<DestinoDeCheckout> destinos)
    {
        Ligada = regra.Ligada;
        Regras.Clear();
        foreach (var alinhamento in regra.Todos) Regras.Add(AlinhamentoEditavel.De(alinhamento));
        AtualizarDestinos(destinos);
    }

    public void AtualizarDestinos(IReadOnlyList<DestinoDeCheckout> destinos)
    {
        var opcoes = destinos.ToList();
        var selecoes = Regras.Select(regra =>
        {
            var salvo = DestinoDeCheckout.Salvo(regra.Montar());
            if (salvo is null) return (Regra: regra, Opcao: (DestinoDeCheckout?)null);
            var opcao = opcoes.Find(salvo.MesmoDestino);
            if (opcao is null) opcoes.Add(opcao = salvo);
            return (Regra: regra, Opcao: opcao);
        }).ToArray();

        Destinos = opcoes;
        OnPropertyChanged(nameof(Destinos));
        foreach (var (regra, opcao) in selecoes) regra.Destino = opcao;
    }

    public RegraDeCheckout Montar() => RegraDeCheckout.Com(Ligada, [.. Regras.Select(r => r.Montar())]);

    [RelayCommand]
    void Adicionar() => Regras.Add(new AlinhamentoEditavel { Nome = Textos.Formatar("RegraDeCheckoutNova", Regras.Count + 1) });

    [RelayCommand]
    void Remover(AlinhamentoEditavel? regra)
    {
        if (regra is not null) Regras.Remove(regra);
    }
}
