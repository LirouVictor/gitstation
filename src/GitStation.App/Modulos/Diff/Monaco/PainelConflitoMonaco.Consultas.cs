using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Pedido de blame ou histórico de um arquivo numa revisão de um dos lados do conflito.</summary>
public sealed record ConsultaDoConflito(string Revisao, string Caminho, string Lado);

public partial class PainelConflitoMonaco
{
    ConsultaDoLado? _consultaAtual;
    ConsultaDoLado? _consultaEntrando;
    JanelaAlteracoesDoCommit? _janelaAlteracoes;

    internal event Action<ConsultaDoConflito>? PediuBlame;

    internal event Action<ConsultaDoConflito>? PediuHistorico;

    /// <summary>
    /// Liga o blame e o histórico de cada painel de cima à revisão do lado (HEAD à esquerda, o commit que vem à direita). Lado sem o
    /// arquivo (DU, UA...) ou sem commit para consultar fica com os botões desativados e a dica com o motivo.
    /// </summary>
    internal void DefinirConsultas(string codigo)
    {
        if (Arquivo is not { Lados: var lados }) return;
        BotaoAlteracoesDoCommit.Visibility = Arquivo.AlteracoesDoCommit is null ? Visibility.Collapsed : Visibility.Visible;
        _consultaAtual = lados.ConsultaAtual(codigo);
        _consultaEntrando = lados.ConsultaEntrando(codigo);
        Ligar(BlameAtual, _consultaAtual, lados.TituloAtual);
        Ligar(HistoricoAtual, _consultaAtual, lados.TituloAtual);
        Ligar(BlameEntrando, _consultaEntrando, lados.TituloEntrando);
        Ligar(HistoricoEntrando, _consultaEntrando, lados.TituloEntrando);
    }

    void AoAlteracoesDoCommit(object sender, RoutedEventArgs e)
    {
        if (Arquivo is not { AlteracoesDoCommit: { } alteracoes } arquivo) return;
        _janelaAlteracoes?.Close();
        var janela = new JanelaAlteracoesDoCommit(arquivo.Caminho, alteracoes, _ponte.TemaDoEditor, Window.GetWindow(this));
        _janelaAlteracoes = janela;
        janela.Closed += (_, _) => _janelaAlteracoes = null;
        janela.Show();
    }

    static void Ligar(Pilula pilula, ConsultaDoLado consulta, string titulo)
    {
        pilula.IsEnabled = consulta.Disponivel;
        pilula.ToolTip = consulta.Disponivel ? $"{pilula.Texto} · {titulo} ({consulta.Revisao})" : consulta.Motivo;
    }

    void AoBlame(object sender, RoutedEventArgs e)
    {
        if (Consulta(sender) is { } consulta) PediuBlame?.Invoke(consulta);
    }

    void AoHistorico(object sender, RoutedEventArgs e)
    {
        if (Consulta(sender) is { } consulta) PediuHistorico?.Invoke(consulta);
    }

    ConsultaDoConflito? Consulta(object botao)
    {
        if (Arquivo is not { } arquivo) return null;
        var atual = botao == BlameAtual || botao == HistoricoAtual;
        var (consulta, lado) = atual ? (_consultaAtual, arquivo.Lados.TituloAtual) : (_consultaEntrando, arquivo.Lados.TituloEntrando);
        return consulta is { Revisao: { } revisao } ? new(revisao, arquivo.Caminho, lado) : null;
    }
}
