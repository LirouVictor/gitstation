using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Diff.Conflito;

/// <summary>Arquivos em conflito do repositório à esquerda, o escolhido sendo resolvido à direita.</summary>
public partial class JanelaConflito : FluentWindow
{
    readonly ServicoConflito _servico;
    readonly IServicoDeDialogos _dialogos;
    readonly IPerguntaDeLado _pergunta;
    readonly string _repo;
    bool _podeFechar;
    string? _mostrado;

    JanelaConflito(ServicoConflito servico, IServicoDeDialogos dialogos, IPerguntaDeLado pergunta, string repo)
    {
        (_servico, _dialogos, _pergunta, _repo) = (servico, dialogos, pergunta, repo);
        InitializeComponent();
        Controles.CabeNaTela.Ligar(this);
        Animador = new AnimadorLista(ColunaLista, 54, 280);
        Animador.Terminou += Lista.AoMudarEstado;
        Lista.Escolheu += a => _ = AbrirAsync(a);
        Monaco.PediuSalvar += () => _ = SalvarAsync();
        Lista.PediuAtualizar += () => _ = RecarregarAsync();
        Lista.PediuRecolher += Animador.Alternar;
        Loaded += async (_, _) =>
        {
            Painel.Rolagem.LigarJanela(this);
            Title = Barra.Title = $"Resolver conflito - {Path.GetFileName(repo.TrimEnd('\\', '/'))}   •   {(await _servico.LerLadosAsync(repo)).Operacao} em andamento";
            await RecarregarAsync();
        };
        Closed += (_, _) => Painel.Rolagem.Dispose();
    }

    public AnimadorLista Animador { get; }

    public PainelConflito PainelDoConflito => Painel;

    public ListaArquivos ListaDeArquivos => Lista;

    public sealed class Fabrica(ServicoConflito servico, IServicoDeDialogos dialogos, IPerguntaDeLado pergunta,
        JanelaPrincipal.PreferenciasDaJanelaServico? preferencias = null, Core.Configuracoes.ServicoDeConfiguracoes? configuracoes = null,
        Core.Repos.IGit? git = null)
    {
        /// <summary>
        /// Resolve na ferramenta de Configurações > Git e só volta quando ela fecha, como a janela do GitStation (modal):
        /// quem chamou segue para "continuar" o merge, o rebase ou o cherry-pick.
        /// </summary>
        public async Task AbrirAsync(string repo, Window dona)
        {
            var atual = configuracoes?.Atual;
            var ferramenta = Core.Configuracoes.FerramentasDeDiff.Normalizar(atual?.Git.FerramentaDeDiff);
            var abertura = atual is null || git is null ? Core.Resultado.Ok<AberturaDoDiff>(new AberturaDoDiff.Interno())
                : RoteadorDeDiff.DecidirConflito(repo, ferramenta,
                    ferramenta == Core.Configuracoes.FerramentasDeDiff.Tortoise ? FerramentasExternasDeDiff.TortoiseProc(atual.Caminhos.TortoiseGit) : null,
                    ferramenta == Core.Configuracoes.FerramentasDeDiff.WinMerge ? FerramentasExternasDeDiff.WinMergeExe(atual.Caminhos.WinMerge) : null);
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
                            await new DialogosDiff(dona).InformarAsync("WinMerge", erro);
                    }
                    finally { dona.IsEnabled = true; }
                    break;
                default:
                    var janela = Criar(repo);
                    Controles.ServicoDeJanelas.CentralizarNaDona(janela, dona);
                    janela.ShowDialog();
                    break;
            }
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
                await new DialogosDiff(dona).InformarAsync("Não foi possível abrir a ferramenta de conflitos", ex.Message);
            }
            finally { dona.IsEnabled = true; }
        }

        public JanelaConflito Criar(string repo)
        {
            var janela = new JanelaConflito(servico, dialogos, pergunta, repo);
            janela.Monaco.LigarPreferencias(preferencias);
            return janela;
        }
    }

    public async Task RecarregarAsync()
    {
        var lista = await _servico.ListarAsync(_repo);
        if (!lista.EhOk)
        {
            await _dialogos.MostrarErroAsync(lista.Erro);
            return;
        }
        _mostrado = null;
        var vazio = lista.Valor.Count == 0;
        Vazio.Text = vazio ? "Não há arquivos em conflito neste repositório." : "";
        Vazio.Visibility = vazio ? Visibility.Visible : Visibility.Collapsed;
        Painel.Visibility = vazio || _usaMonaco ? Visibility.Hidden : Visibility.Visible;
        Monaco.Visibility = !vazio && _usaMonaco ? Visibility.Visible : Visibility.Collapsed;
        BotaoSalvar.IsEnabled = !vazio;
        Lista.Definir(lista.Valor);
    }

    /// <summary>Grava o resultado, marca resolvido e passa para o próximo arquivo.</summary>
    public async Task SalvarAsync()
    {
        if ((_usaMonaco ? Monaco.Arquivo : Painel.Arquivo) is not { } arquivo) return;
        var linhas = _usaMonaco ? await Monaco.LinhasDoResultadoAsync() : Painel.LinhasDoResultado();
        var resultado = await _servico.GravarAsync(_repo, arquivo, linhas);
        if (!resultado.EhOk)
        {
            await _dialogos.MostrarErroAsync(resultado.Erro);
            if (_usaMonaco) Monaco.Ir(1);
            else Painel.Ir(1);
            return;
        }
        if (_usaMonaco) Monaco.Salvo();
        else Painel.Resultado.Editor.Document.UndoStack.ClearAll();
        await RecarregarAsync();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_podeFechar || !TemAlteracao) return;
        e.Cancel = true;
        _ = ConfirmarFechamentoAsync();
    }

    async Task AbrirAsync(ArquivoAlterado arquivo)
    {
        if (arquivo.Caminho == _mostrado) return;
        if (TemAlteracao && !await ConfirmarDescarteAsync())
        {
            Lista.VoltarPara(_mostrado);
            return;
        }
        var forma = await _servico.ClassificarAsync(_repo, arquivo);
        if (forma == FormaDeResolver.Texto)
        {
            var carga = await _servico.CarregarAsync(_repo, arquivo.Caminho);
            if (!carga.EhOk)
            {
                await _dialogos.MostrarErroAsync(carga.Erro);
                return;
            }
            _mostrado = arquivo.Caminho;
            await MostrarTextoAsync(carga.Valor);
            return;
        }
        await ResolverSemTextoAsync(arquivo, forma);
    }

    /// <summary>Binário ou excluído de um lado não dá para juntar: pergunta quem fica e já marca resolvido.</summary>
    async Task ResolverSemTextoAsync(ArquivoAlterado arquivo, FormaDeResolver forma)
    {
        var lados = await _servico.LerLadosAsync(_repo);
        var titulo = $"Resolver conflito - {arquivo.Caminho}";
        LadoEscolhido? lado = forma switch
        {
            FormaDeResolver.Excluir => LadoEscolhido.Excluir,
            FormaDeResolver.EscolherLado => await _pergunta.PerguntarAsync(titulo, $"{arquivo.Caminho} é binário: não dá para juntar as duas versões.",
                (lados.UsarEntrando, LadoEscolhido.Entrando), (lados.UsarAtual, LadoEscolhido.Atual)),
            _ => await _pergunta.PerguntarAsync(titulo, $"{arquivo.Caminho}: {ServicoConflito.Descricao(arquivo.CodigoStatus)}.",
                ("Manter o arquivo", LadoEscolhido.Manter), ("Excluir o arquivo", LadoEscolhido.Excluir)),
        };
        if (lado is not { } escolhido) return;
        var resultado = await _servico.ResolverAsync(_repo, arquivo, escolhido);
        if (!resultado.EhOk) await _dialogos.MostrarErroAsync(resultado.Erro);
        await RecarregarAsync();
    }

    bool _usaMonaco;
    bool _monacoIndisponivel;

    bool TemAlteracao => _usaMonaco ? Monaco.TemAlteracao : Painel.TemAlteracao;

    /// <summary>Monaco em dois painéis quando o WebView2 está disponível; senão, o editor clássico de três painéis.</summary>
    async Task MostrarTextoAsync(ArquivoEmConflito arquivo)
    {
        if (!_monacoIndisponivel)
        {
            Monaco.Visibility = Visibility.Visible;
            Painel.Visibility = Visibility.Hidden;
            _monacoIndisponivel = !await Monaco.IniciarAsync();
        }
        _usaMonaco = !_monacoIndisponivel;
        Monaco.Visibility = _usaMonaco ? Visibility.Visible : Visibility.Collapsed;
        Painel.Visibility = _usaMonaco ? Visibility.Hidden : Visibility.Visible;
        // No Monaco o "Salvar e marcar resolvido" fica na barra, como o "Salvar" do diff.
        BotoesDoClassico.Visibility = _usaMonaco ? Visibility.Collapsed : Visibility.Visible;
        if (_usaMonaco) Monaco.Mostrar(arquivo);
        else await Painel.MostrarAsync(arquivo);
    }

    Task<bool> ConfirmarDescarteAsync() =>
        _dialogos.ConfirmarAsync(new Previa("Resolver conflito", "Descartar as escolhas feitas neste arquivo?\n\nO arquivo continua em conflito, como estava.", []));

    async Task ConfirmarFechamentoAsync()
    {
        if (!await ConfirmarDescarteAsync()) return;
        _podeFechar = true;
        // Fechar dentro da volta do diálogo é ignorado pelo WPF (a janela ainda está saindo do Closing): fecha no próximo ciclo.
        _ = Dispatcher.BeginInvoke(Close, System.Windows.Threading.DispatcherPriority.Background);
    }

    void AoTecla(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.B && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Animador.Alternar();
            e.Handled = true;
        }
        else if (_usaMonaco && Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
        {
            // Com o foco na barra (WPF), Ctrl+Z/Ctrl+Y vão para o resultado, como se o editor estivesse com o teclado.
            if (e.Key == Key.Z) Monaco.Desfazer();
            else Monaco.Refazer();
            e.Handled = true;
        }
        else if (!_usaMonaco && Painel.Tecla(e)) e.Handled = true;
    }

    void AoSalvar(object sender, RoutedEventArgs e) => _ = SalvarAsync();

    void AoFechar(object sender, RoutedEventArgs e) => Close();
}
