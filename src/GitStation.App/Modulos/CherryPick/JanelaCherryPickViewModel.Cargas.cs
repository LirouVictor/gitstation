using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public sealed partial class JanelaCherryPickViewModel
{
    readonly FilaDeCargasDoHistorico _cargasDeHistorico;
    bool _descartado;

    internal Task CarregarMaisAsync(PainelDeHistorico painel) =>
        _descartado ? Task.CompletedTask : _cargasDeHistorico.AgendarPaginaAsync(painel);

    IEnumerable<PainelDeHistorico> EmOrdemDeCarga(IEnumerable<PainelDeHistorico> paineis) =>
        paineis.OrderByDescending(painel => painel == PainelAtual);

    Task CarregarCherryPickAsync(IEnumerable<PainelDeHistorico> paineis, bool atualizarBranches = false) =>
        Task.WhenAll(EmOrdemDeCarga(paineis).Select(painel => _cargasDeHistorico.AgendarAsync(painel, atualizar =>
        {
            var estado = FiltrosAtuais();
            return painel.CarregarAsync(estado.Escopo, estado.Merges, atualizar, estado.Filtro);
        }, atualizarBranches)));

    Task CarregarConsultaAsync(bool atualizar = false, PainelDeHistorico? painelAlterado = null)
    {
        if (PainelAtual is null) return Task.CompletedTask;
        var atuais = FiltrosAtuais();
        if (!PesquisarEmTodosProjetos) _filtros[PainelAtual] = atuais;
        return Task.WhenAll(EmOrdemDeCarga(Paineis.Where(p => painelAlterado is null || p == painelAlterado))
            .Select(painel => ConsultarOuFiltrarAsync(painel, atualizar, enfileirar: true)));
    }

    Task ConsultarOuFiltrarAsync(PainelDeHistorico painel, bool atualizar, bool enfileirar)
    {
        var atuais = FiltrosAtuais();
        var estado = PesquisarEmTodosProjetos ? atuais : EstadoDaAba(painel);
        var chave = (estado.Escopo, estado.Merges, Completo: estado.Filtro != new FiltroHistorico());
        var jaLido = _leituras.TryGetValue(painel, out var anterior);
        if ((!LerAbasOcultas(PesquisarEmTodosProjetos, atuais) && !Visivel(painel)) || (!atualizar && jaLido && anterior == chave))
            return painel.FiltrarAsync(estado.Filtro);

        // Ao ocupar a vaga, a aba, o escopo e os filtros podem ter mudado.
        if (enfileirar)
        {
            if (_cargasDeHistorico.EmCurso(painel)) _leituras.Remove(painel);
            return _cargasDeHistorico.AgendarAsync(painel, forcar => ConsultarOuFiltrarAsync(painel, forcar, enfileirar: false), atualizar);
        }

        _leituras[painel] = chave;
        return painel.CarregarAsync(chave.Escopo, chave.Merges, atualizar || !jaLido, estado.Filtro);
    }
}
