using System.ComponentModel;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Configuracoes;

public sealed partial class ConfiguracoesViewModel
{
    void ObservarAlteracoesManuais()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FetchMinutos) or nameof(FetchAutomatico) or nameof(FetchComTags)
                or nameof(EditorGpuNoNavegador) or nameof(PastaDasWorktrees) or nameof(Diff)
                or nameof(ExecutavelDiff) or nameof(ArgumentosDiff) or nameof(ArgumentosConflito) or nameof(SaidaRecolhida) or nameof(EditorDasPastas) or nameof(ArgumentosDoEditor)
                or nameof(SshSelecionado) or nameof(ExecutavelPlink) or nameof(ChavePpk)
                or nameof(BloquearPush) or nameof(BloquearExclusao) or nameof(BranchesProtegidas)
                or nameof(ValidarCommit) or nameof(AceitarTicket) or nameof(TiposDeCommit))
                AoEditarConfiguracao();
        };
        Checkout.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Checkout.Ligada)) AoEditarConfiguracao();
        };

        AlinhamentoEditavel[] observadas = [];
        void ObservarRegras()
        {
            foreach (var regra in observadas) regra.PropertyChanged -= AoEditarRegra;
            observadas = [.. Checkout.Regras];
            foreach (var regra in observadas) regra.PropertyChanged += AoEditarRegra;
        }
        ObservarRegras();
        Checkout.Regras.CollectionChanged += (_, _) => { ObservarRegras(); AoEditarConfiguracao(); };
    }

    void AoEditarRegra(object? sender, PropertyChangedEventArgs e) => AoEditarConfiguracao();

    void AoEditarConfiguracao()
    {
        if (Mensagem == Textos.Ler("ConfigSalvas") || Mensagem == Textos.Ler("ConfigAlteracoesDescartadas"))
            Avisar("");
        AtualizarEstadoDaGravacao();
    }

    void AtualizarEstadoDaGravacao()
    {
        OnPropertyChanged(nameof(TemAlteracoesPendentes));
        SalvarCommand.NotifyCanExecuteChanged();
        DescartarCommand.NotifyCanExecuteChanged();
    }
}
