using System.Windows.Input;
using System.Windows.Threading;
using GitStation.Core.Busca;
using GitStation.Core.Historico;
using ICSharpCode.AvalonEdit.Search;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>
/// Busca de arquivo do Explorador: todos os arquivos da revisão aberta viram sugestões (nome e caminho, partes do caminho
/// valem). Ctrl+P foca o campo e Enter abre a prévia. Ctrl+F busca no texto da prévia quando há um arquivo aberto.
/// </summary>
public partial class JanelaExploradorGit
{
    IReadOnlyList<EntradaDaArvore> _arquivos = [];
    int _versaoDaRevisao;
    bool _temTextoDeArquivo;
    SearchPanel? _buscaDoConteudo;

    void LigarBusca()
    {
        BuscaDeArquivo.IsEnabled = false;
        var focar = new CommunityToolkit.Mvvm.Input.RelayCommand(FocarBusca);
        InputBindings.Add(new KeyBinding(focar, Key.P, ModifierKeys.Control));
        BuscaDeArquivo.Confirmou += texto => _ = AbrirArquivoAsync(texto);
        ArquivoMonaco.PediuBuscaDeArquivo += FocarBusca;
        PreviewKeyDown += AoTeclaDoEditor;
        Conteudo.PreviewMouseWheel += AoRolarEditor;
        Closed += (_, _) => _buscaDoConteudo?.Uninstall();
    }

    void AoTeclaDoEditor(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            BuscarNoConteudo();
            e.Handled = true;
        }
        else if (PassoDoZoom(e.Key, Keyboard.Modifiers) is { } passo)
        {
            if (ArquivoMonaco.IsVisible) ArquivoMonaco.AlterarZoom(passo);
            else if (_temTextoDeArquivo) _previa.AlterarZoom(passo);
            else return;
            e.Handled = true;
        }
    }

    internal static int? PassoDoZoom(Key tecla, ModifierKeys modificadores)
    {
        if (modificadores is not (ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))) return null;
        return tecla switch
        {
            Key.Add or Key.OemPlus => 1,
            Key.Subtract or Key.OemMinus => -1,
            Key.D0 or Key.NumPad0 when modificadores == ModifierKeys.Control => 0,
            _ => null,
        };
    }

    void AoRolarEditor(object sender, MouseWheelEventArgs e)
    {
        if (!_temTextoDeArquivo || Keyboard.Modifiers != ModifierKeys.Control || e.Delta == 0) return;
        _previa.AlterarZoom(Math.Sign(e.Delta));
        e.Handled = true;
    }

    internal SearchPanel? BuscarNoConteudo()
    {
        if (ArquivoMonaco.IsVisible)
        {
            ArquivoMonaco.BuscarNoConteudo();
            return null;
        }
        if (!_temTextoDeArquivo)
        {
            FocarBusca();
            return null;
        }
        if (_buscaDoConteudo is null)
        {
            _buscaDoConteudo = SearchPanel.Install(Conteudo);
            _buscaDoConteudo.Localization = new BuscaNoEditorEmPortugues();
            _buscaDoConteudo.SetResourceReference(SearchPanel.MarkerBrushProperty, "Tema.Amarelo");
        }
        _buscaDoConteudo.Open();
        if (Conteudo.SelectedText is { Length: > 0 } selecao && !selecao.Contains('\n') && !selecao.Contains('\r'))
            _buscaDoConteudo.SearchPattern = selecao;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (!_buscaDoConteudo.IsClosed) _buscaDoConteudo.Reactivate(); });
        return _buscaDoConteudo;
    }

    sealed class BuscaNoEditorEmPortugues : Localization
    {
        public override string MatchCaseText => "Diferenciar maiúsculas e minúsculas";
        public override string MatchWholeWordsText => "Palavras inteiras";
        public override string UseRegexText => "Expressão regular";
        public override string FindNextText => "Próxima ocorrência (Enter)";
        public override string FindPreviousText => "Ocorrência anterior (Shift+Enter)";
        public override string ErrorText => "Erro na busca";
        public override string NoMatchesFoundText => "Nenhuma ocorrência encontrada";
    }

    void FocarBusca()
    {
        if (!BuscaDeArquivo.IsVisible || !BuscaDeArquivo.IsEnabled) return;
        BuscaDeArquivo.Focus();
    }

    void LimparBusca()
    {
        _arquivos = [];
        BuscaDeArquivo.IsEnabled = false;
        BuscaDeArquivo.ItemsSource = null;
        BuscaDeArquivo.Limpar();
    }

    async Task CarregarArquivosAsync(string repo, string commit, int versaoDaRevisao)
    {
        var lidos = await _git.ListarArquivosAsync(repo, commit);
        if (versaoDaRevisao != _versaoDaRevisao || !lidos.EhOk) return;
        _arquivos = lidos.Valor;
        BuscaDeArquivo.ItemsSource = _arquivos.Select(a => a.Caminho).ToList();
        BuscaDeArquivo.IsEnabled = true;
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
        if (!BuscaDeArquivo.IsEnabled) return;
        if (Encontrar(_arquivos, texto) is not { } arquivo)
        {
            Status.Text = $"Nenhum arquivo com \"{texto}\" em {_revisaoAberta}.";
            return;
        }

        if (_pastas.TryPeek(out var pastaAberta) && EntradaNaPastaAberta(arquivo.Caminho) is { } visivel)
        {
            Status.Text = RotuloDaPasta(pastaAberta.Pasta);
            SelecionarEntrada(visivel);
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

        var leitura = _leitura + 1;
        await ListarAsync();
        if (leitura == _leitura && EntradaNaPastaAberta(arquivo.Caminho) is { } entrada) SelecionarEntrada(entrada);
    }

    EntradaDaArvore? EntradaNaPastaAberta(string caminho) =>
        (Entradas.ItemsSource as IEnumerable<EntradaDaArvore>)?.FirstOrDefault(e => e.Caminho == caminho);

    void SelecionarEntrada(EntradaDaArvore entrada)
    {
        Entradas.SelectedItem = entrada;
        Entradas.ScrollIntoView(entrada);
        BuscaDeArquivo.Limpar();
        Entradas.Focus();
    }
}
