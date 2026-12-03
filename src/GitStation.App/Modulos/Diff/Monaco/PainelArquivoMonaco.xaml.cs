using System.Windows.Controls;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Prévia somente leitura de um arquivo, com os comandos nativos do Monaco.</summary>
public partial class PainelArquivoMonaco : UserControl
{
    PonteMonaco? _ponte;
    int _carga;

    public PainelArquivoMonaco()
    {
        InitializeComponent();
        Unloaded += (_, _) => _ponte?.Fechar();
    }

    internal ServicoDoTemaDoEditor? TemaDoEditor { get; set; }

    internal event Action? PediuBuscaDeArquivo;
    internal event Action<IntervaloDeLinhas>? PediuHistoricoDeLinhas;

    PonteMonaco CriarPonte()
    {
        var ponte = new PonteMonaco(Area, Estado, this) { TemaDoEditor = TemaDoEditor };
        ponte.Recebeu += (tipo, dados) =>
        {
            if (tipo == "tecla" && dados.GetProperty("tecla").GetString() == "BuscarArquivo") PediuBuscaDeArquivo?.Invoke();
            if (tipo == "historicoDeLinhas" && dados.GetProperty("carga").GetInt32() == _carga)
                PediuHistoricoDeLinhas?.Invoke(PainelMonaco.LerIntervalo(dados));
        };
        return ponte;
    }

    internal Task<bool> IniciarAsync() => (_ponte ??= CriarPonte()).IniciarAsync();

    internal void Mostrar(string caminho, string texto)
    {
        _ponte?.Enviar("arquivo", new { Caminho = caminho, Texto = texto, Carga = ++_carga });
        _ponte?.DefinirVisibilidade(true);
    }

    internal void Limpar()
    {
        _carga++;
        _ponte?.DefinirVisibilidade(false);
        _ponte?.Enviar("limparArquivo");
    }

    internal void BuscarNoConteudo() => _ponte?.BuscarNoConteudo();

    internal void AlterarZoom(int passo) => _ponte?.Enviar("zoom", new { Passo = passo });

    internal Task<string> AvaliarAsync(string script) => _ponte?.AvaliarAsync(script) ?? Task.FromResult("null");
}
