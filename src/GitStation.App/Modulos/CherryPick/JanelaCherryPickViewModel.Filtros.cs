using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Filtros da tela e de cada aba: o que muda ao digitar, trocar de aba ou pesquisar em todos os projetos.</summary>
public sealed partial class JanelaCherryPickViewModel
{
    partial void OnTextoChanged(string value) => Reagendar();

    partial void OnPesquisarEmTodosProjetosChanging(bool value)
    {
        if (value && !_restaurando && PainelAtual is { } painel)
            _filtros[painel] = FiltrosAtuais();
    }

    // Desmarcar devolve à aba atual os filtros que ela tinha antes da pesquisa em todos os projetos.
    partial void OnPesquisarEmTodosProjetosChanged(bool value)
    {
        if (_restaurando) return;
        if (!value && PainelAtual is { } painel) Restaurar(EstadoDaAba(painel));
        Reagendar();
    }

    partial void OnAutorChanged(string value) => Reagendar();

    partial void OnDeChanged(DateTime? value) => Reagendar();

    partial void OnAteChanged(DateTime? value) => Reagendar();

    partial void OnEscopoChanged(string value) => AoMudarEscopo();

    partial void OnMostrarMergesChanged(bool value) => AoMudarEscopo();

    void AoMudarEscopo()
    {
        if (_restaurando || _descartado) return;
        if (!_consulta) RecarregarAsync().SemEsperar();
        else if (_carregou) CarregarConsultaAsync().SemEsperar();
    }

    partial void OnLadoALadoChanged(bool value)
    {
        OnPropertyChanged(nameof(AbasVisiveis));
        AtualizarVisibilidade();
        if (_consulta && _carregou) CarregarConsultaAsync().SemEsperar();
    }

    partial void OnPainelAtualChanging(PainelDeHistorico? oldValue, PainelDeHistorico? newValue)
    {
        if (_consulta && !_restaurando && !PesquisarEmTodosProjetos && oldValue is not null) _filtros[oldValue] = FiltrosAtuais();
    }

    partial void OnPainelAtualChanged(PainelDeHistorico? value)
    {
        AtualizarVisibilidade();
        if (!_consulta || _restaurando || value is null) return;
        // Na pesquisa em todos os projetos os filtros valem para todas as abas: trocar de aba não mexe neles.
        if (!PesquisarEmTodosProjetos) Restaurar(EstadoDaAba(value));
        if (_carregou) CarregarConsultaAsync().SemEsperar();
    }

    void Restaurar(FiltrosDaAba estado)
    {
        _restaurando = true;
        (Texto, Autor, De, Ate) = (estado.Filtro.Texto, estado.Filtro.Autor, estado.Filtro.De, estado.Filtro.Ate);
        (Escopo, MostrarMerges) = (estado.Escopo, estado.Merges);
        _restaurando = false;
    }

    FiltrosDaAba EstadoDaAba(PainelDeHistorico painel) => _filtros.GetValueOrDefault(painel) ?? new(new());

    FiltrosDaAba FiltrosAtuais() => new(new(Texto, Autor, De, Ate), Escopo, MostrarMerges);

    /// <summary>As abas ocultas só leem na pesquisa em todos os projetos e quando há o que procurar, para o resultado já estar lá.</summary>
    internal static bool LerAbasOcultas(bool emTodos, FiltrosDaAba atuais) =>
        emTodos && (atuais.Filtro != new FiltroHistorico() || atuais.Escopo.Trim() != "HEAD");

    void Reagendar()
    {
        if (_restaurando || _descartado) return;
        _debounce.Stop();
        _debounce.Start();
    }

    Task FiltrarAsync()
    {
        if (_consulta) return _carregou ? CarregarConsultaAsync() : Task.CompletedTask;
        var filtro = FiltrosAtuais().Filtro;
        return Task.WhenAll(Paineis.Select(painel => painel.FiltrarAsync(filtro)));
    }
}
