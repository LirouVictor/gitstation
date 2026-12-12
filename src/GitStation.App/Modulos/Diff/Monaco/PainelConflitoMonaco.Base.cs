using System.Text.Json;
using System.Windows;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Monaco;

public partial class PainelConflitoMonaco
{
    sealed record ComparacaoDaBase(string Texto, int[] Tamanhos, IReadOnlyList<Bloco> Atual, IReadOnlyList<Bloco> Entrando);

    Task<ComparacaoDaBase>? _calculandoBase;
    bool _baseEnviada;
    double[] _largurasDaBase = [1, 1, 1];

    bool ClassificaCherryPick => Arquivo is { BaseTextual: true, Lados.Operacao: "cherry-pick" };
    bool ExibeBase => ChavePaineis.IsChecked && ChaveBase.IsChecked && ChaveBase.IsEnabled;

    void TrocarArquivoDaBase(ArquivoEmConflito arquivo)
    {
        _calculandoBase = null;
        _baseEnviada = false;
        AjustarCabecalhosDaBase(false);
        ChaveBase.IsEnabled = arquivo.BaseTextual;
        AtualizarBaseAsync().SemEsperar();
    }

    void AoExibirBase(object sender, RoutedEventArgs e) => AtualizarBaseAsync().SemEsperar();

    async Task AtualizarBaseAsync()
    {
        if (Arquivo is not { } arquivo) return;
        var carga = _carga;
        var classificar = ClassificaCherryPick && ChaveOrigens.IsChecked;
        if (ExibeBase || classificar)
        {
            _calculandoBase ??= Task.Run(() => CompararComBase(arquivo));
            var comparacao = await _calculandoBase;
            if (carga != _carga || !IsLoaded) return;
            if (!_baseEnviada)
            {
                _ponte.Enviar("baseConflito", new { Carga = carga, Comparacao = comparacao });
                _baseEnviada = true;
            }
        }
        var mostrar = ExibeBase && _baseEnviada;
        AjustarCabecalhosDaBase(mostrar);
        _ponte.Enviar("exibirBaseConflito", new { Carga = carga, Mostrar = mostrar, Classificar = ClassificaCherryPick && ChaveOrigens.IsChecked });
    }

    void ReceberLargurasDaBase(JsonElement mensagem)
    {
        if (!mensagem.TryGetProperty("larguras", out var json) || json.ValueKind != JsonValueKind.Array || json.GetArrayLength() != 3) return;
        var larguras = new double[3];
        for (var i = 0; i < larguras.Length; i++)
        {
            var parte = json[i];
            if (parte.ValueKind != JsonValueKind.Number || !parte.TryGetDouble(out larguras[i]) || larguras[i] is not (> 0 and <= 1)) return;
        }
        _largurasDaBase = larguras;
        AjustarCabecalhosDaBase(ExibeBase && _baseEnviada);
    }

    void AjustarCabecalhosDaBase(bool mostrar)
    {
        ColunaAtual.Width = new GridLength(mostrar ? _largurasDaBase[0] : 1, GridUnitType.Star);
        ColunaBase.Width = mostrar ? new GridLength(_largurasDaBase[1], GridUnitType.Star) : new GridLength(0);
        ColunaEntrando.Width = new GridLength(mostrar ? _largurasDaBase[2] : 1, GridUnitType.Star);
        CabecalhoBase.Visibility = mostrar ? Visibility.Visible : Visibility.Collapsed;
    }

    static ComparacaoDaBase CompararComBase(ArquivoEmConflito arquivo) =>
        new(string.Join('\n', arquivo.Origem), [arquivo.Atual.Count, arquivo.Origem.Count, arquivo.Entrando.Count],
            BlocosDiff.Entre(arquivo.Origem, arquivo.Atual), BlocosDiff.Entre(arquivo.Origem, arquivo.Entrando));
}
