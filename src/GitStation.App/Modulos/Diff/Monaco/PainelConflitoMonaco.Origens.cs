using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.Diff.Monaco;

public partial class PainelConflitoMonaco
{
    readonly LeituraDePrevia _leituraDasOrigens = new();
    Func<ArquivoEmConflito, CancellationToken, Task<OrigensDoConflito>>? _lerOrigens;
    OrigensDoConflito? _origens;

    internal void LigarOrigens(Func<ArquivoEmConflito, CancellationToken, Task<OrigensDoConflito>> ler) => _lerOrigens = ler;

    void TrocarArquivoDasOrigens()
    {
        _leituraDasOrigens.Cancelar();
        _origens = null;
        ChaveOrigens.IsEnabled = ClassificaCherryPick || (_lerOrigens is not null && (_consultaAtual?.Disponivel == true || _consultaEntrando?.Disponivel == true));
        if (ChaveOrigens.IsChecked) CarregarOrigens();
    }

    void AoExibirOrigens(object sender, RoutedEventArgs e)
    {
        AtualizarBaseAsync().SemEsperar();
        if (ChaveOrigens.IsChecked)
        {
            CarregarOrigens();
            return;
        }
        _leituraDasOrigens.Cancelar();
        EstadoDasOrigens.Visibility = Visibility.Collapsed;
        _ponte.Enviar("origensConflito", new { Carga = _carga });
    }

    void CarregarOrigens()
    {
        if (Arquivo is not { } arquivo || _lerOrigens is not { } ler || !ChaveOrigens.IsEnabled)
        {
            EstadoDasOrigens.Visibility = Visibility.Collapsed;
            return;
        }
        EstadoDasOrigens.Visibility = Visibility.Visible;
        if (_origens is { } guardadas)
        {
            MostrarOrigens(guardadas);
            return;
        }
        EstadoDasOrigens.Text = Textos.Ler("ConflitoOrigensCarregando");
        _leituraDasOrigens.LerAsync(async cancelar =>
        {
            var origens = await ler(arquivo, cancelar);
            if (!cancelar.IsCancellationRequested) MostrarOrigens(origens);
        }).SemEsperar();
    }

    void MostrarOrigens(OrigensDoConflito origens)
    {
        var disponivel = origens.Atual.Count + origens.Entrando.Count > 0;
        _origens = disponivel ? origens : null;
        if (disponivel || ClassificaCherryPick) AtualizarDicaDasOrigens();
        else EstadoDasOrigens.Text = Textos.Ler("ConflitoOrigensIndisponiveis");
        _ponte.Enviar("origensConflito", new
        {
            Carga = _carga, Atual = ParaOEditor(origens.Atual), Entrando = ParaOEditor(origens.Entrando),
            Base = ParaOEditor(origens.Base), Recebido = origens.Recebido is { } c ? new { c.Curto, c.Autor, c.Resumo } : null,
        });
    }

    void AtualizarDicaDasOrigens()
    {
        if ((_origens is not null || ClassificaCherryPick) && ChaveOrigens.IsChecked)
            EstadoDasOrigens.Text = Textos.Ler(ChavePaineis.IsChecked ? "ConflitoOrigensSobreALinha" : "ConflitoOrigensSobreOBloco");
    }

    static IEnumerable<object> ParaOEditor(IReadOnlyList<BlocoDeBlame> blocos) =>
        blocos.Select(b => new { b.Inicio, b.Fim, b.Commit.Curto, b.Commit.Autor, b.Commit.Resumo });
}
