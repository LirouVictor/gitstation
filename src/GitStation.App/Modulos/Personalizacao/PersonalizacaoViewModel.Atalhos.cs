using GitStation.Core;
using CommunityToolkit.Mvvm.Input;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>Seção Atalhos: a lista filtrada e o gesto capturado pela tela.</summary>
public sealed partial class PersonalizacaoViewModel
{
    partial void OnFiltroDeAtalhosChanged(string value) => Reconstruir();

    /// <summary>Chamado pela tela com o gesto digitado no campo de captura.</summary>
    public void DefinirAtalho(Gesto gesto)
    {
        if (Selecionada is null) { MensagemDeAtalho = "Escolha um comando na lista."; return; }
        Gravar(m => m.Definir(Selecionada.Id, gesto.ToString()), $"{Selecionada.Texto}: {gesto}");
    }

    [RelayCommand]
    void RemoverAtalho()
    {
        if (Selecionada is null) return;
        Gravar(m => m.Definir(Selecionada.Id, ""), $"{Selecionada.Texto}: sem atalho");
    }

    [RelayCommand]
    void RestaurarAtalho()
    {
        if (Selecionada is null) return;
        Gravar(m => { m.Restaurar(Selecionada.Id); return Resultado.Ok(); }, $"{Selecionada.Texto}: atalho padrão");
    }

    [RelayCommand]
    void RestaurarTodosOsAtalhos() => Gravar(m => { m.RestaurarTodos(); return Resultado.Ok(); }, "Todos os atalhos voltaram ao padrão.");

    void Gravar(Func<MapaDeAtalhos, Resultado<Nada>> mudanca, string aviso)
    {
        var mapa = _atalhos.Montar();
        var r = mudanca(mapa);
        if (!r.EhOk)
        {
            MensagemDeAtalho = _comandos.Todos.Aggregate(r.Erro.ToString(), (texto, c) => texto.Replace($"\"{c.Id}\"", $"\"{c.Texto}\"", StringComparison.Ordinal));
            return;
        }

        _aparencia.Alterar(p => p with { Atalhos = new Dictionary<string, string>(mapa.Trocas) });
        MensagemDeAtalho = aviso;
    }

    void Reconstruir()
    {
        var mapa = _atalhos.Mapa;
        var anterior = Selecionada?.Id;
        var termos = FiltroDeAtalhos.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Atalhos.Clear();
        foreach (var c in _comandos.Todos.OrderBy(c => c.Grupo, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Texto, StringComparer.CurrentCultureIgnoreCase))
        {
            var linha = new LinhaDeAtalho(c.Id, c.Texto, c.Grupo, mapa.Efetivo(c.Id), mapa.Personalizado(c.Id));
            if (termos.All(t => $"{c.Texto} {c.Grupo} {linha.Atalho}".Contains(t, StringComparison.CurrentCultureIgnoreCase))) Atalhos.Add(linha);
        }

        Selecionada = Atalhos.FirstOrDefault(l => l.Id == anterior);
    }
}
