using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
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
        Lista.Escolheu += a => _ = AbrirAsync(a);
        Monaco.PediuSalvar += () => _ = SalvarAsync();
        Lista.PediuAtualizar += () => _ = AtualizarAsync();
        Lista.PediuRecolher += Animador.Alternar;
        Closed += (_, _) => _leituraDaPrevia.Cancelar();
        Loaded += async (_, _) =>
        {
            Title = Barra.Title = $"Resolver conflito - {Path.GetFileName(repo.TrimEnd('\\', '/'))}   •   {(await _servico.LerLadosAsync(repo)).Operacao} em andamento";
            await RecarregarAsync();
        };
    }

    public AnimadorLista Animador { get; }

    public ListaArquivos ListaDeArquivos => Lista;

    public sealed class Fabrica(ServicoConflito servico,
        JanelaPrincipal.PreferenciasDaJanelaServico? preferencias = null, Core.Configuracoes.ServicoDeConfiguracoes? configuracoes = null,
        Core.Repos.IGit? git = null, Monaco.ServicoDoTemaDoEditor? temaDoEditor = null)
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
                    Controles.ServicoDeJanelas.CentralizarNaDona(janela, dona, modal: true);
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
            var janela = new JanelaConflito(servico, repo);
            janela.Monaco.LigarTemaDoEditor(temaDoEditor);
            janela.Monaco.LigarPreferencias(preferencias);
            return janela;
        }
    }

    public async Task RecarregarAsync()
    {
        _leituraDaPrevia.Cancelar();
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
        Monaco.Visibility = vazio ? Visibility.Collapsed : Visibility.Visible;
        Lista.Definir(lista.Valor);
    }

    /// <summary>Grava o resultado, marca resolvido e passa para o próximo arquivo.</summary>
    public async Task SalvarAsync()
    {
        if (Monaco.Arquivo is not { } arquivo) return;
        _leituraDaPrevia.Cancelar();
        var linhas = await Monaco.LinhasDoResultadoAsync();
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
        _ = Dispatcher.InvokeAsync(ConfirmarFechamentoAsync);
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
        var previa = await _servico.PrepararEscolhaAsync(_repo, arquivo, cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!previa.EhOk)
        {
            await _dialogos.MostrarErroAsync(previa.Erro);
            return;
        }
        if (previa.Valor.Forma == FormaDeResolver.Texto)
        {
            var carga = await _servico.CarregarAsync(_repo, arquivo.Caminho, cancelar);
            if (cancelar.IsCancellationRequested) return;
            if (!carga.EhOk)
            {
                await _dialogos.MostrarErroAsync(carga.Erro);
                return;
            }
            await MostrarTextoAsync(carga.Valor, cancelar);
            return;
        }
        await ResolverSemTextoAsync(previa.Valor);
    }

    /// <summary>Binário ou excluído de um lado não dá para juntar: pergunta quem fica e já marca resolvido.</summary>
    async Task ResolverSemTextoAsync(EscolhaDeConflito previa)
    {
        var (arquivo, forma, lados) = previa;
        var titulo = $"Resolver conflito - {arquivo.Caminho}";
        LadoEscolhido? lado = forma switch
        {
            FormaDeResolver.Excluir => LadoEscolhido.Excluir,
            FormaDeResolver.EscolherLado => await _dialogos.PerguntarAsync(titulo, $"{arquivo.Caminho} é binário: não dá para juntar as duas versões.",
                (lados.UsarEntrando, LadoEscolhido.Entrando), (lados.UsarAtual, LadoEscolhido.Atual)),
            _ => await _dialogos.PerguntarAsync(titulo, $"{arquivo.Caminho}: {ServicoConflito.Descricao(arquivo.CodigoStatus)}.",
                ("Manter o arquivo", LadoEscolhido.Manter), ("Excluir o arquivo", LadoEscolhido.Excluir)),
        };
        if (lado is not { } escolhido) return;
        var resultado = await _servico.ResolverAsync(_repo, previa, escolhido);
        if (resultado.EhOk) await RecarregarAsync();
        else await _dialogos.MostrarErroAsync(resultado.Erro);
    }

    bool TemAlteracao => Monaco.TemAlteracao;

    /// <summary>Resolve no Monaco (três painéis). Sem WebView2 Runtime, explica como seguir com uma ferramenta externa.</summary>
    async Task MostrarTextoAsync(ArquivoEmConflito arquivo, CancellationToken cancelar)
    {
        Monaco.Visibility = Visibility.Visible;
        var iniciou = await Monaco.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (iniciou)
        {
            Monaco.Mostrar(arquivo);
            _mostrado = arquivo.Caminho;
            return;
        }
        Monaco.Visibility = Visibility.Collapsed;
        Vazio.Text = "O editor de conflitos precisa do Microsoft Edge WebView2 Runtime, que não foi encontrado.\n" +
            "Instale-o (go.microsoft.com/fwlink/p/?LinkId=2124703) ou escolha TortoiseGit ou WinMerge em Configurações > Git.";
        Vazio.Visibility = Visibility.Visible;
    }
    Task<bool> ConfirmarDescarteAsync() =>
        _dialogos.ConfirmarAsync(new Previa("Resolver conflito", "Descartar as escolhas feitas neste arquivo?\n\nO arquivo continua em conflito, como estava.", []));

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
