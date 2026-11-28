using System.Windows.Input;
using GitStation.Core.Busca;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>
/// Busca de arquivo do Explorador: todos os arquivos da revisão aberta viram sugestões (nome e caminho, partes do caminho
/// valem). Ctrl+P ou Ctrl+F focam o campo; Enter abre a pasta do arquivo e mostra a prévia dele.
/// </summary>
public partial class JanelaExploradorGit
{
    IReadOnlyList<EntradaDaArvore> _arquivos = [];

    void LigarBusca()
    {
        var focar = new CommunityToolkit.Mvvm.Input.RelayCommand(FocarBusca);
        InputBindings.Add(new KeyBinding(focar, Key.P, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(focar, Key.F, ModifierKeys.Control));
        BuscaDeArquivo.Confirmou += texto => _ = AbrirArquivoAsync(texto);
    }

    void FocarBusca()
    {
        if (_pedido is { Reflog: true }) return;
        BuscaDeArquivo.Focus();
    }

    async Task CarregarArquivosAsync(string repo, string commit)
    {
        BuscaDeArquivo.ItemsSource = null;
        _arquivos = [];
        var lidos = await _git.ListarArquivosAsync(repo, commit);
        if (commit != _commit || !lidos.EhOk) return;
        _arquivos = lidos.Valor;
        BuscaDeArquivo.ItemsSource = _arquivos.Select(a => a.Caminho).ToList();
    }

    /// <summary>O caminho exato (sugestão escolhida) ou, se o texto foi digitado sem escolher, o arquivo que mais combina com ele.</summary>
    internal static EntradaDaArvore? Encontrar(IReadOnlyList<EntradaDaArvore> arquivos, string texto)
    {
        var exato = arquivos.FirstOrDefault(a => a.Caminho == texto)
            ?? arquivos.FirstOrDefault(a => a.Caminho.Equals(texto, StringComparison.OrdinalIgnoreCase));
        if (exato is not null) return exato;
        var melhor = new IndiceDeSugestoes(arquivos.Select(a => a.Caminho), caminhos: true).Buscar(texto, 1);
        return melhor.Count == 0 ? null : arquivos.First(a => a.Caminho == melhor[0].Texto);
    }

    internal async Task AbrirArquivoAsync(string texto)
    {
        if (Encontrar(_arquivos, texto) is not { } arquivo)
        {
            Status.Text = $"Nenhum arquivo com \"{texto}\" em {_revisaoAberta}.";
            return;
        }

        // Refaz a pilha de pastas até a do arquivo: "Subir pasta" continua voltando uma de cada vez.
        _pastas.Clear();
        _pastas.Push((_commit, ""));
        var pastas = arquivo.Caminho.Split('/')[..^1];
        for (var i = 1; i <= pastas.Length; i++)
        {
            var pasta = string.Join('/', pastas[..i]);
            _pastas.Push(($"{_commit}:{pasta}", pasta + "/"));
        }

        await ListarAsync();
        if (Entradas.ItemsSource is not IEnumerable<EntradaDaArvore> entradas || entradas.FirstOrDefault(e => e.Caminho == arquivo.Caminho) is not { } entrada) return;
        Entradas.SelectedItem = entrada;
        Entradas.ScrollIntoView(entrada);
        BuscaDeArquivo.Limpar();
        Entradas.Focus();
    }
}
