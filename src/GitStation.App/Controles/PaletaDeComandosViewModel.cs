using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.App.Localizacao;

namespace GitStation.App.Controles;

public sealed partial class PaletaDeComandosViewModel(
    ICatalogoDeComandos catalogo, IServicoDeDialogos dialogos) : ObservableObject
{
    [ObservableProperty]
    string _busca = string.Empty;

    [ObservableProperty]
    IReadOnlyList<ItemDaPaleta> _itens = [];

    [ObservableProperty]
    ItemDaPaleta? _selecionado;

    /// <summary>Pedido de fechar depois de escolher um comando.</summary>
    public event Action? Concluido;

    public void Reiniciar()
    {
        Busca = string.Empty;
        Filtrar();
    }

    /// <summary>Move a seleção com as setas, dando a volta nas pontas.</summary>
    public void Mover(int passo)
    {
        if (Itens.Count == 0) return;
        if (Selecionado is null)
        {
            // Sem nada escolhido (a lista abaixo da busca da janela principal), a seta para cima vai ao último.
            Selecionado = passo > 0 ? Itens[0] : Itens[^1];
            return;
        }

        var atual = Itens.ToList().IndexOf(Selecionado);
        Selecionado = Itens[(atual + passo + Itens.Count) % Itens.Count];
    }

    partial void OnBuscaChanged(string value) => Filtrar();

    void Filtrar()
    {
        Itens = BuscaDeComandos.Filtrar(catalogo.Todos, Busca);
        Selecionado = Itens.Count > 0 ? Itens[0] : null;
    }

    [RelayCommand]
    async Task ExecutarAsync()
    {
        if (Selecionado is not { Bloqueado: false } item) return;
        Concluido?.Invoke();
        try
        {
            await item.Comando.ExecutarAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await dialogos.MostrarErroAsync(new Core.Erro(Textos.Formatar("PaletaNaoExecutou", item.Comando.Texto), ex.Message));
        }
    }
}
