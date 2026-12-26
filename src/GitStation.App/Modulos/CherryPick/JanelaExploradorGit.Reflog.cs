using GitStation.App.Localizacao;
using System.Windows;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public partial class JanelaExploradorGit
{
    static string TodosOsTipos => Textos.Ler("ReflogTodosOsTipos");
    IReadOnlyList<EntradaDoReflog>? _reflog;

    async Task LerReflogAsync(PedidoExploradorGit pedido)
    {
        var leitura = ++_leitura;
        var selecionada = Entradas.SelectedItem as EntradaDoReflog;
        var tipo = TipoReflog.SelectedItem as string;
        _reflog = null;
        Entradas.ItemsSource = null;
        MostrarTexto("");
        MolduraDoConteudo.Visibility = Visibility.Collapsed;
        Status.Text = Textos.Ler("Carregando");
        var resultado = await _git.ReflogAsync(pedido.Projeto.Caminho);
        if (leitura != _leitura) return;
        if (!resultado.EhOk)
        {
            Status.Text = resultado.Erro.ToString();
            return;
        }

        string[] tipos = [TodosOsTipos, .. resultado.Valor.Select(e => e.Tipo)
            .Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        TipoReflog.ItemsSource = tipos;
        TipoReflog.SelectedItem = tipo is not null && tipos.Contains(tipo) ? tipo : TodosOsTipos;
        _reflog = resultado.Valor;
        MostrarReflog(selecionada);
    }

    void AoFiltrarReflog(object sender, RoutedEventArgs e) => MostrarReflog(Entradas?.SelectedItem as EntradaDoReflog);

    void MostrarReflog(EntradaDoReflog? selecionada)
    {
        if (_reflog is null || _pedido is not { Reflog: true }) return;
        var filtradas = FiltrarReflog(_reflog, BuscaReflog.Text, TipoReflog.SelectedItem as string, DataReflog.SelectedDate);
        Entradas.ItemsSource = filtradas;
        if (selecionada is not null)
            Entradas.SelectedItem = filtradas.FirstOrDefault(e => e.Hash == selecionada.Hash
                && e.Data == selecionada.Data && e.Descricao == selecionada.Descricao);
        Status.Text = filtradas.Count == 0 ? Textos.Ler("ReflogNenhumaMovimentacao") : Textos.Formatar("ReflogContagem", filtradas.Count, _reflog.Count);
    }

    internal static IReadOnlyList<EntradaDoReflog> FiltrarReflog(IEnumerable<EntradaDoReflog> entradas, string busca, string? tipo, DateTime? desde)
    {
        var termos = busca.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. entradas.Where(e =>
            (tipo is null || tipo == TodosOsTipos || e.Tipo.Equals(tipo, StringComparison.OrdinalIgnoreCase))
            && (desde is null || e.Data?.Date >= desde.Value.Date)
            && termos.All(t => e.Hash.Contains(t, StringComparison.OrdinalIgnoreCase)
                || e.Rotulo.Contains(t, StringComparison.OrdinalIgnoreCase)))];
    }
}
