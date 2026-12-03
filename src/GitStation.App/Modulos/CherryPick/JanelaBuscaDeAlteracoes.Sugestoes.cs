using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.Core.Busca;
using GitStation.Core.Historico;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.CherryPick;

public partial class JanelaBuscaDeAlteracoes
{
    readonly ExploradorGit _explorador;
    readonly LeituraDePrevia _leituraDasSugestoes = new();
    Task? _carregamentoDasSugestoes;

    async void AoEditarArquivo(object sender, TextChangedEventArgs e)
    {
        AtualizarBotoes();
        if (Arquivo is not null && Arquivo.Text.Length > 0) await CarregarSugestoesAsync();
    }

    async void AoFocarArquivo(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Arquivo.Text.Length > 0) await CarregarSugestoesAsync();
    }

    async Task CarregarSugestoesAsync()
    {
        if (_emCurso is not null || _carregamentoDasSugestoes is not null || Arquivo.ItemsSource is not null || _projetos.Length == 0) return;
        var projetos = _projetos;
        var carregamento = _leituraDasSugestoes.LerAsync(async cancelar =>
        {
            var (caminhos, indice) = await PrepararSugestoesAsync(projetos, cancelar);
            if (!cancelar.IsCancellationRequested) Arquivo.DefinirSugestoesPreparadas(caminhos, indice);
        });
        _carregamentoDasSugestoes = carregamento;
        try { await carregamento; }
        finally { if (_carregamentoDasSugestoes == carregamento) _carregamentoDasSugestoes = null; }
    }

    async Task<(string[] Caminhos, IndiceDeSugestoes Indice)> PrepararSugestoesAsync(Projeto[] projetos, CancellationToken cancelar)
    {
        var porProjeto = new IReadOnlyList<EntradaDaArvore>[projetos.Length];
        await Parallel.ForEachAsync(Enumerable.Range(0, projetos.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = cancelar }, async (i, ct) =>
            {
                var lista = await _explorador.ListarArquivosAsync(projetos[i].Caminho, "HEAD", ct);
                porProjeto[i] = lista.ValorOu([]);
            }).ConfigureAwait(false);
        var caminhos = porProjeto.SelectMany(p => p).Select(a => a.Caminho).Distinct(StringComparer.Ordinal).ToArray();
        cancelar.ThrowIfCancellationRequested();
        return (caminhos, new IndiceDeSugestoes(caminhos, caminhos: true));
    }

    void CancelarSugestoes()
    {
        _carregamentoDasSugestoes = null;
        _leituraDasSugestoes.Cancelar();
    }
}
