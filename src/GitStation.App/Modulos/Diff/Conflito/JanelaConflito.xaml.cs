using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Diff.Conflito;

/// <summary>Arquivos em conflito do repositório à esquerda, o escolhido sendo resolvido à direita.</summary>
public partial class JanelaConflito : FluentWindow
{
    readonly ServicoConflito _servico;
    readonly DialogosDiff _dialogos;
    readonly string _repo;
    readonly LeituraDePrevia _leituraDaPrevia = new();
    bool _podeFechar;
    bool _confirmandoFechamento;
    string? _mostrado;

    JanelaConflito(ServicoConflito servico, string repo)
    {
        (_servico, _repo) = (servico, repo);
        _dialogos = new DialogosDiff(this);
        InitializeComponent();
        Controles.CabeNaTela.Ligar(this);
        Icones.IconeDaJanela.Ligar(this);
        Animador = new AnimadorLista(ColunaLista, 54, 280);
        Animador.Terminou += Lista.AoMudarEstado;
        Lista.Escolheu += a => AbrirAsync(a).SemEsperar();
        Lista.PediuExportarConflito += a => ExportarAsync(a).SemEsperar();
        Monaco.PediuSalvar += () => SalvarAsync().SemEsperar();
        Monaco.LigarOrigens((arquivo, cancelar) => _servico.LerOrigensAsync(_repo, arquivo, cancelar));
        Lista.PediuAtualizar += () => AtualizarAsync().SemEsperar();
        Lista.PediuRecolher += Animador.Alternar;
        Closed += (_, _) => _leituraDaPrevia.Cancelar();
        Loaded += async (_, _) =>
        {
            await _leituraDaPrevia.LerAsync(async cancelar =>
            {
                var lados = await _servico.LerLadosAsync(repo, cancelar);
                if (cancelar.IsCancellationRequested) return;
                Title = Barra.Title = Textos.Formatar("ConflitoTituloJanela", Path.GetFileName(repo.TrimEnd('\\', '/')), lados.Operacao);
            });
            if (IsVisible) await RecarregarAsync();
        };
    }

    public AnimadorLista Animador { get; }

    public ListaArquivos ListaDeArquivos => Lista;

    async Task ExportarAsync(ArquivoAlterado arquivo)
    {
        var nome = arquivo.Nome;
        var caixa = new SaveFileDialog
        {
            Title = Textos.Ler("ConflitoExportarArquivo"),
            FileName = $"{Path.GetFileNameWithoutExtension(nome)}-00000000{Path.GetExtension(nome)}",
            DefaultExt = Path.GetExtension(nome),
            OverwritePrompt = true,
        };
        if (caixa.ShowDialog(this) != true) return;
        var resultado = await _servico.ExportarAsync(_repo, arquivo.Caminho, caixa.FileName);
        if (!resultado.EhOk) await _dialogos.MostrarErroAsync(resultado.Erro);
    }

    public sealed class Fabrica(ServicoConflito servico,
        JanelaPrincipal.PreferenciasDaJanelaServico? preferencias = null, Core.Configuracoes.ServicoDeConfiguracoes? configuracoes = null,
        Core.Repos.IGit? git = null, Monaco.ServicoDoTemaDoEditor? temaDoEditor = null, IServicoDeJanelas? janelas = null)
    {
        readonly Dictionary<string, (JanelaConflito Janela, Task Fechamento)> _abertas = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Resolve na ferramenta escolhida e espera seu fechamento antes de devolver o controle à operação.</summary>
        public async Task AbrirAsync(string repo, Window dona)
        {
            var atual = configuracoes?.Atual;
            var ferramenta = Core.Configuracoes.FerramentasDeDiff.Normalizar(atual?.Git.FerramentaDeDiff);
            var abertura = atual is null || git is null ? Core.Resultado.Ok<AberturaDoDiff>(new AberturaDoDiff.Interno())
                : RoteadorDeDiff.DecidirConflito(repo, ferramenta,
                    ferramenta == Core.Configuracoes.FerramentasDeDiff.Tortoise ? FerramentasExternasDeDiff.TortoiseProc(atual.Caminhos.TortoiseGit) : null,
                    ferramenta == Core.Configuracoes.FerramentasDeDiff.WinMerge ? FerramentasExternasDeDiff.WinMergeExe(atual.Caminhos.WinMerge) : null, atual.Caminhos);
            if (!abertura.EhOk)
            {
                await new DialogosDiff(dona).MostrarErroAsync(abertura.Erro);
                return;
            }
            switch (abertura.Valor)
            {
                case AberturaDoDiff.Programa programa:
                    await EsperarProgramaAsync(programa, dona);
                    break;
                case AberturaDoDiff.DiffToolDoGit mergetool:
                    dona.IsEnabled = false;
                    try
                    {
                        var resultado = await git!.ExecutarBrutoAsync(mergetool.Comando);
                        if (!resultado.Sucesso && resultado.TextoErro.Trim() is { Length: > 0 } erro)
                            await new DialogosDiff(dona).InformarAsync(Core.Configuracoes.FerramentasDeDiff.Nome(ferramenta), erro);
                    }
                    finally { dona.IsEnabled = true; }
                    break;
                default:
                    await MostrarEditorAsync(repo, dona);
                    break;
            }
        }

        async Task MostrarEditorAsync(string repo, Window origem)
        {
            var bloquearOrigem = origem != Application.Current.MainWindow && origem.IsEnabled;
            if (bloquearOrigem) origem.IsEnabled = false;
            try { await MostrarEditorAsync(repo); }
            finally { if (bloquearOrigem) origem.IsEnabled = true; }
        }

        async Task MostrarEditorAsync(string repo)
        {
            var caminho = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));
            if (_abertas.TryGetValue(caminho, out var aberta))
            {
                ServicoDeJanelas.Restaurar(aberta.Janela);
                await aberta.Fechamento;
                return;
            }

            var janela = Criar(repo);
            janela.Closed += (_, _) => _abertas.Remove(caminho);
            var fechamento = ServicoDeJanelas.MostrarAteFecharAsync(janela);
            if (janela.IsVisible) _abertas.Add(caminho, (janela, fechamento));
            await fechamento;
        }

        static async Task EsperarProgramaAsync(AberturaDoDiff.Programa programa, Window dona)
        {
            dona.IsEnabled = false;
            try
            {
                using var processo = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(programa.Exe, programa.Argumentos) { UseShellExecute = false });
                if (processo is not null) await processo.WaitForExitAsync();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                await new DialogosDiff(dona).InformarAsync(Textos.Ler("ConflitoFalhaFerramenta"), ex.Message);
            }
            finally { dona.IsEnabled = true; }
        }

        public JanelaConflito Criar(string repo)
        {
            var janela = new JanelaConflito(servico, repo);
            janela.Monaco.LigarTemaDoEditor(temaDoEditor);
            janela.Ajuda.TemaDoEditor = temaDoEditor;
            janela.Monaco.LigarPreferencias(preferencias);
            if (janelas is not null) janela.LigarConsultas(janelas);
            return janela;
        }
    }

    public Task RecarregarAsync() => _leituraDaPrevia.LerAsync(RecarregarAsync);

    async Task RecarregarAsync(CancellationToken cancelar)
    {
        var lista = await _servico.ListarAsync(_repo, cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!lista.EhOk)
        {
            await _dialogos.MostrarErroAsync(lista.Erro);
            return;
        }
        _mostrado = null;
        var vazio = lista.Valor.Count == 0;
        Vazio.Text = vazio ? Textos.Ler("ConflitoNenhumArquivo") : "";
        Vazio.Visibility = vazio ? Visibility.Visible : Visibility.Collapsed;
        Monaco.Visibility = vazio ? Visibility.Collapsed : Visibility.Visible;
        Lista.Definir(lista.Valor);
    }

    /// <summary>Grava o resultado, marca resolvido e passa para o próximo arquivo.</summary>
    public async Task SalvarAsync()
    {
        // Ctrl+S e o botão juntos: um salvamento por vez.
        if (Monaco.Arquivo is not { } arquivo || _salvando) return;
        _salvando = true;
        try { await SalvarArquivoAsync(arquivo); }
        finally { _salvando = false; }
    }

    bool _salvando;

    async Task SalvarArquivoAsync(ArquivoEmConflito arquivo)
    {
        _leituraDaPrevia.Cancelar();
        IReadOnlyList<string> linhas;
        try { linhas = await Monaco.LinhasDoResultadoAsync(); }
        catch (EditorParouException parou)
        {
            await _dialogos.MostrarErroAsync(PainelMonaco.ErroDoEditorParado(parou));
            return;
        }
        var resultado = await _servico.GravarAsync(_repo, arquivo, linhas);
        if (!resultado.EhOk)
        {
            await _dialogos.MostrarErroAsync(resultado.Erro);
            Monaco.Ir(1);
            return;
        }
        Monaco.Salvo();
        await RecarregarAsync();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_podeFechar || (!TemAlteracao && !_confirmandoFechamento)) return;
        e.Cancel = true;
        if (_confirmandoFechamento) return;
        _confirmandoFechamento = true;
        _ = Dispatcher.InvokeAsync(() => ConfirmarFechamentoAsync().SemEsperar());
    }

    Task AbrirAsync(ArquivoAlterado arquivo) => _leituraDaPrevia.LerAsync(cancelar => AbrirAsync(arquivo, cancelar));

    async Task AbrirAsync(ArquivoAlterado arquivo, CancellationToken cancelar)
    {
        if (arquivo.Caminho == _mostrado) return;
        if (TemAlteracao)
        {
            var confirmou = await ConfirmarDescarteAsync();
            if (cancelar.IsCancellationRequested) return;
            if (!confirmou)
            {
                Lista.VoltarPara(_mostrado);
                return;
            }
        }
        // Uma leitura só classifica e carrega (antes eram duas, ~20 processos de git em série por troca de arquivo).
        var abertura = await _servico.AbrirAsync(_repo, arquivo, cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!abertura.EhOk)
        {
            await _dialogos.MostrarErroAsync(abertura.Erro);
            return;
        }
        if (abertura.Valor is AberturaDoConflito.Texto texto)
        {
            await MostrarTextoAsync(texto.Arquivo, arquivo.CodigoStatus, cancelar);
            return;
        }
        await ResolverSemTextoAsync(((AberturaDoConflito.Escolha)abertura.Valor).Previa);
    }

    /// <summary>Binário ou excluído de um lado não dá para juntar: pergunta quem fica e já marca resolvido.</summary>
    async Task ResolverSemTextoAsync(EscolhaDeConflito previa)
    {
        var (arquivo, forma, lados) = previa;
        var titulo = $"{Textos.Ler("ConflitoResolver")} - {arquivo.Caminho}";
        LadoEscolhido? lado = forma switch
        {
            FormaDeResolver.Excluir => LadoEscolhido.Excluir,
            FormaDeResolver.EscolherLado => await _dialogos.PerguntarAsync(titulo, Textos.Formatar("ConflitoBinario", arquivo.Caminho),
                (lados.UsarEntrando, LadoEscolhido.Entrando), (lados.UsarAtual, LadoEscolhido.Atual)),
            _ => await _dialogos.PerguntarAsync(titulo, $"{arquivo.Caminho}: {ServicoConflito.Descricao(arquivo.CodigoStatus)}.",
                (Textos.Ler("ConflitoManter"), LadoEscolhido.Manter), (Textos.Ler("ConflitoExcluir"), LadoEscolhido.Excluir)),
        };
        if (lado is not { } escolhido) return;
        var resultado = await _servico.ResolverAsync(_repo, previa, escolhido);
        if (resultado.EhOk) await RecarregarAsync();
        else await _dialogos.MostrarErroAsync(resultado.Erro);
    }

    bool TemAlteracao => Monaco.TemAlteracao;

    /// <summary>Resolve no Monaco (três painéis). Sem WebView2 Runtime, explica como seguir com uma ferramenta externa.</summary>
    async Task MostrarTextoAsync(ArquivoEmConflito arquivo, string codigo, CancellationToken cancelar)
    {
        Monaco.Visibility = Visibility.Visible;
        var iniciou = await Monaco.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (iniciou)
        {
            Monaco.Mostrar(arquivo, codigo);
            _mostrado = arquivo.Caminho;
            return;
        }
        Monaco.Visibility = Visibility.Collapsed;
        Vazio.Text = Textos.Ler("ConflitoSemWebView");
        Vazio.Visibility = Visibility.Visible;
    }
    Task<bool> ConfirmarDescarteAsync() =>
        _dialogos.ConfirmarAsync(new Previa(Textos.Ler("ConflitoResolver"), Textos.Ler("ConflitoDescartarEscolhas"), []) { Destrutiva = true });

    async Task AtualizarAsync()
    {
        if (!TemAlteracao || await ConfirmarDescarteAsync()) await RecarregarAsync();
    }

    async Task ConfirmarFechamentoAsync()
    {
        try
        {
            if (!await ConfirmarDescarteAsync()) return;
            _podeFechar = true;
            _ = Dispatcher.InvokeAsync(Close);
        }
        finally { _confirmandoFechamento = false; }
    }

    void AoTecla(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.B && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Animador.Alternar();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
        {
            // Com o foco na barra (WPF), Ctrl+Z/Ctrl+Y vão para o resultado, como se o editor estivesse com o teclado.
            if (e.Key == Key.Z) Monaco.Desfazer();
            else Monaco.Refazer();
            e.Handled = true;
        }
    }

}
