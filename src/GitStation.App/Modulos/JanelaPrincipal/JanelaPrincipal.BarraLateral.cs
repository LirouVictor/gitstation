using System.Windows;
using System.Windows.Input;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Barra lateral: grupos, regra de checkout, Esquecidos e atalho das configurações.</summary>
public partial class JanelaPrincipal
{
    void AoAlternarBarra(object sender, RoutedEventArgs e) => AlternarBarra();

    void AoClicarGrupo(object sender, MouseButtonEventArgs e)
    {
        if (_ignorarCliqueDoGrupo) return;
        if (((FrameworkElement)sender).DataContext is ItemDeGrupo grupo)
            _modelo.BarraLateral.AlternarGrupo(grupo, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }

    void AoMudarConfiguracoes(object? sender, EventArgs e) => Dispatcher.Invoke(AtualizarRegraDeCheckout);

    void AtualizarRegraDeCheckout()
    {
        var ligada = _configuracoes.Atual.RegraDeCheckout.Ligada;
        var estado = Textos.Ler(ligada ? "RegraLigada" : "RegraDesligada");
        _atualizandoInterruptorDaRegra = true;
        try { InterruptorDaRegra.IsChecked = ligada; }
        finally { _atualizandoInterruptorDaRegra = false; }
        AtalhoRegraCompacto.Tag = ligada;
        AtalhoRegraCompacto.ToolTip = Textos.Formatar("RegraDica", estado);
        System.Windows.Automation.AutomationProperties.SetName(AtalhoRegraCompacto, Textos.Formatar("RegraNomeAcessivel", estado));
    }

    void AoAlternarRegraDeCheckout(object sender, MouseButtonEventArgs e) => AlternarRegraDeCheckout();

    void AlternarRegraDeCheckout() =>
        DefinirRegraDeCheckout(!_configuracoes.Atual.RegraDeCheckout.Ligada);

    void AoMudarInterruptorDaRegra(object sender, RoutedEventArgs e)
    {
        if (!_atualizandoInterruptorDaRegra)
            DefinirRegraDeCheckout(InterruptorDaRegra.IsChecked == true);
    }

    void DefinirRegraDeCheckout(bool ligada)
    {
        var atual = _configuracoes.Atual;
        if (atual.RegraDeCheckout.Ligada == ligada) return;
        var regra = atual.RegraDeCheckout with { Ligada = ligada };
        if (ligada && regra.Validar() is not null)
        {
            AtualizarRegraDeCheckout();
            _janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id, Configuracoes.JanelaDeConfiguracoes.SecaoRegrasDeCheckout);
            return;
        }

        var resultado = _configuracoes.Salvar(atual with { RegraDeCheckout = regra });
        if (!resultado.EhOk) Notificar(Textos.Ler("RegraCheckout"), resultado.Erro.ToString(), true);
        AtualizarRegraDeCheckout();
    }

    void AoClicarStash(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is StashDaLateral item) _ = _acoes.VerStashesDoProjetoAsync(item.Projeto);
    }

    void AoClicarCabecalhoEsquecidos(object sender, MouseButtonEventArgs e) =>
        _modelo.BarraLateral.EsquecidosRecolhidos = !_modelo.BarraLateral.EsquecidosRecolhidos;

    void AoClicarMaisStashes(object sender, MouseButtonEventArgs e) => _modelo.BarraLateral.TodosOsStashes = !_modelo.BarraLateral.TodosOsStashes;

    void AoClicarBranchesParaLimpar(object sender, MouseButtonEventArgs e) =>
        _ = _manutencao.LimparSobrasAsync(_modelo.BarraLateral.ProjetosParaLimpar);

    void AoClicarConfiguracoes(object sender, MouseButtonEventArgs e) =>
        _janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id);
}
