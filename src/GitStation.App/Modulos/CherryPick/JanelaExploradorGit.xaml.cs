using GitStation.App.Localizacao;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Texto;
using GitStation.Core;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>O que abrir no Explorador. <see cref="Arquivo"/> já vem selecionado, com a prévia (histórico e blame abrem por aqui).</summary>
public sealed record PedidoExploradorGit(Projeto Projeto, string Revisao = "HEAD", bool Reflog = false, string? Arquivo = null);

public partial class JanelaExploradorGit : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.explorador";
    public const string IdReflog = "git.reflog";

    readonly ExploradorGit _git;
    readonly JanelaDiff.Fabrica _diff;
    readonly IServicoDeDialogos _dialogos;
    readonly IServicoDeJanelas _janelas;
    readonly CoordenadorDeOperacoes _coordenador;
    readonly SugestoesDeBranches _sugestoes;
    readonly Stack<(string Objeto, string Pasta)> _pastas = new();
    readonly LeituraDePrevia _leituraDoArquivo = new();
    PedidoExploradorGit? _pedido;
    string _commit = "";
    string _revisaoAberta = "";
    int _leitura;

    public JanelaExploradorGit(ContextoDeJanela contexto, ExploradorGit git, JanelaDiff.Fabrica diff,
        IServicoDeDialogos dialogos, IServicoDeJanelas janelas, CoordenadorDeOperacoes coordenador, SugestoesDeBranches sugestoes,
        Diff.Monaco.ServicoDoTemaDoEditor? temaDoEditor = null) : base(contexto)
    {
        (_git, _diff, _dialogos, _coordenador) = (git, diff, dialogos, coordenador);
        _janelas = janelas;
        _sugestoes = sugestoes;
        InitializeComponent();
        ArquivoMonaco.TemaDoEditor = temaDoEditor;
        ArquivoMonaco.PediuHistoricoDeLinhas += AbrirHistoricoDasLinhas;
        _previa = new PreviaNoTemaDoEditor(Conteudo, MolduraDoConteudo, temaDoEditor);
        _previa.Mudou += () => { if (_realce is not null) _realce.Sintaxe = _previa.Sintaxe; };
        LigarBusca();
        Loaded += async (_, _) => await RecarregarAsync();
        Closed += (_, _) => { _leitura++; _versaoDaRevisao++; _leituraDoArquivo.Cancelar(); _previa.Desligar(); };
    }

    readonly PreviaNoTemaDoEditor _previa;

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoExploradorGit pedido) return;
        _pedido = pedido;
        Revisao.Text = pedido.Revisao;
        RevisaoComparada.Text = "";
        Revisao.ItemsSource = RevisaoComparada.ItemsSource = null;
        Title = $"{(pedido.Reflog ? "Reflog" : Textos.Ler("ExploradorTitulo"))} · {pedido.Projeto.Nome}";
        BarraArvore.Visibility = pedido.Reflog ? Visibility.Collapsed : Visibility.Visible;
        BarraReflog.Visibility = pedido.Reflog ? Visibility.Visible : Visibility.Collapsed;
        PainelReflog.Visibility = BarraReflog.Visibility;
        FiltrosReflog.Visibility = BarraReflog.Visibility;
        BuscaDeArquivo.Visibility = pedido.Reflog ? Visibility.Collapsed : Visibility.Visible;
        if (!pedido.Reflog) CarregarSugestoesAsync(pedido).SemEsperar();
        if (IsLoaded) RecarregarAsync().SemEsperar();
    }

    async Task CarregarSugestoesAsync(PedidoExploradorGit pedido)
    {
        var revisoes = await _sugestoes.RevisoesAsync([pedido.Projeto]);
        if (ReferenceEquals(_pedido, pedido)) Revisao.ItemsSource = RevisaoComparada.ItemsSource = revisoes;
    }

    internal async Task RecarregarAsync()
    {
        if (_pedido is not { } pedido) return;
        if (pedido.Reflog)
        {
            await LerReflogAsync(pedido);
            return;
        }
        var versaoDaRevisao = ++_versaoDaRevisao;
        _commit = _revisaoAberta = "";
        LimparBusca();
        Entradas.ItemsSource = null;
        _pastas.Clear();
        var leitura = ++_leitura;
        MostrarTexto("");
        Status.Text = Textos.Ler("Carregando");
        var repo = pedido.Projeto.Caminho;
        var revisao = Revisao.Text.Trim();
        if (string.IsNullOrWhiteSpace(revisao)) revisao = "HEAD";
        var commit = await _git.ResolverAsync(repo, revisao);
        if (leitura != _leitura) return;
        if (!commit.EhOk)
        {
            Status.Text = commit.Erro.ToString();
            return;
        }
        _commit = commit.Valor;
        _revisaoAberta = revisao;
        _pastas.Push((_commit, ""));
        var arquivos = CarregarArquivosAsync(repo, _commit, versaoDaRevisao);
        await ListarAsync();
        if (pedido.Arquivo is not { } arquivo) return;
        await arquivos;
        if (leitura + 1 == _leitura && ReferenceEquals(_pedido, pedido)) await AbrirArquivoAsync(arquivo);
    }

    async Task ListarAsync()
    {
        if (_pedido is not { } pedido || !_pastas.TryPeek(out var pasta)) return;
        Entradas.ItemsSource = null;
        var leitura = ++_leitura;
        MostrarTexto(Textos.Ler("ExplorSelecioneArquivo"));
        var lista = await _git.ListarAsync(pedido.Projeto.Caminho, pasta.Objeto, pasta.Pasta);
        if (leitura != _leitura) return;
        if (lista.EhOk) Entradas.ItemsSource = lista.Valor;
        Status.Text = lista.EhOk ? RotuloDaPasta(pasta.Pasta) : lista.Erro.ToString();
    }

    string RotuloDaPasta(string pasta) => Textos.Formatar("ExplorVisualizando", _revisaoAberta, _commit[..10], pasta);

    async void AoSelecionar(object sender, SelectionChangedEventArgs e)
    {
        _leituraDoArquivo.Cancelar();
        AcoesDoArquivo.IsEnabled = Entradas.SelectedItem is EntradaDaArvore { Arquivo: true };
        if (_pedido is { Reflog: true })
        {
            DetalhesReflog.DataContext = Entradas.SelectedItem;
            DetalhesReflog.Visibility = Entradas.SelectedItem is null ? Visibility.Collapsed : Visibility.Visible;
            InstrucaoReflog.Visibility = Entradas.SelectedItem is null ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        if (_pedido is not { } pedido || Entradas.SelectedItem is null) return;
        var leitura = ++_leitura;
        var entrada = (EntradaDaArvore)Entradas.SelectedItem;
        MostrarTexto(entrada.Caminho);
        if (!entrada.Arquivo) return;
        await _leituraDoArquivo.LerAsync(async cancelar =>
        {
            var conteudo = await _git.LerArquivoAsync(pedido.Projeto.Caminho, entrada, cancelar);
            if (cancelar.IsCancellationRequested || leitura != _leitura) return;
            if (!conteudo.EhOk) MostrarTexto(conteudo.Erro.ToString());
            else await MostrarArquivoAsync(entrada, conteudo.Valor, cancelar);
        });
    }

    async Task MostrarArquivoAsync(EntradaDaArvore entrada, byte[] bytes, CancellationToken cancelar)
    {
        if (Path.GetExtension(entrada.Nome).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
        {
            try
            {
                Imagem.Source = PainelPrevia.DecodificarPrevia(bytes);
                AreaImagem.Visibility = Visibility.Visible;
                MolduraDoConteudo.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or ArgumentException)
            {
                MostrarTexto(Textos.Ler("ExplorImagemInvalida"));
            }
            return;
        }

        if (Codificacoes.Binario(bytes)) { MostrarTexto(Textos.Ler("ExplorBinario")); return; }
        var texto = Codificacoes.Texto(bytes, Codificacoes.Detectar(bytes));
        ArquivoMonaco.Visibility = Visibility.Visible;
        Conteudo.Visibility = Visibility.Collapsed;
        var iniciou = await ArquivoMonaco.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (iniciou) ArquivoMonaco.Mostrar(entrada.Caminho, texto);
        else MostrarTexto(texto, entrada.Nome);
    }

    void MostrarTexto(string texto, string? arquivo = null)
    {
        ArquivoMonaco.Limpar();
        ArquivoMonaco.Visibility = Visibility.Collapsed;
        MolduraDoConteudo.Visibility = Visibility.Visible;
        _temTextoDeArquivo = arquivo is not null;
        if (!_temTextoDeArquivo) _buscaDoConteudo?.Close();
        AreaImagem.Visibility = Visibility.Collapsed;
        Imagem.Source = null;
        Conteudo.Visibility = Visibility.Visible;
        TrocarRealce(null);
        Conteudo.Text = texto;
        Conteudo.ScrollToHome();
        if (arquivo is not null && texto.Length <= LimiteDoRealce && PaletaDeSintaxe.Resolver(arquivo, PaletaDeSintaxe.Automatica) is { } definicao)
            TrocarRealce(new RealceDeArquivo(definicao, Conteudo.Document, _previa.Sintaxe));
    }

    const int LimiteDoRealce = 2 * 1024 * 1024;
    RealceDeArquivo? _realce;

    void TrocarRealce(RealceDeArquivo? novo)
    {
        if (_realce is not null)
        {
            Conteudo.TextArea.TextView.LineTransformers.Remove(_realce);
            _realce.Dispose();
        }
        _realce = novo;
        if (novo is not null) Conteudo.TextArea.TextView.LineTransformers.Add(novo);
    }

    async Task AbrirPastaAsync()
    {
        if (Entradas.SelectedItem is not EntradaDaArvore { Pasta: true } entrada) return;
        _pastas.Push((entrada.Objeto, entrada.Caminho + "/"));
        await ListarAsync();
    }

    async void AoAbrirEntrada(object sender, MouseButtonEventArgs e) => await AbrirPastaAsync();
    async void AoTeclaNaLista(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await AbrirPastaAsync();
    }
    async void AoSubir(object sender, RoutedEventArgs e)
    {
        if (_pastas.Count < 2) return;
        _pastas.Pop();
        await ListarAsync();
    }

    async void AoAbrirRevisao(object sender, RoutedEventArgs e) => await RecarregarAsync();
    async void AoTeclaNaRevisao(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await RecarregarAsync();
    }
    async void AoAtualizarReflog(object sender, RoutedEventArgs e) => await RecarregarAsync();
    void AoHistorico(object sender, RoutedEventArgs e) => AbrirConsulta(JanelaHistoricoDoArquivo.Id);
    void AoBlame(object sender, RoutedEventArgs e) => AbrirConsulta(JanelaBlame.Id);

    IntervaloDeLinhas SelecaoDaPrevia()
    {
        if (!_temTextoDeArquivo || Conteudo.SelectionLength == 0) return default;
        var inicio = Conteudo.Document.GetLineByOffset(Conteudo.SelectionStart).LineNumber;
        var fim = Conteudo.Document.GetLineByOffset(Conteudo.SelectionStart + Conteudo.SelectionLength - 1).LineNumber;
        return new(inicio, fim);
    }

    void AoAbrirMenuDeTexto(object sender, RoutedEventArgs e) => HistoricoDasLinhas.IsEnabled = SelecaoDaPrevia().Valido;

    void AoHistoricoDoTexto(object sender, RoutedEventArgs e) => AbrirHistoricoDasLinhas(SelecaoDaPrevia());

    void AbrirHistoricoDasLinhas(IntervaloDeLinhas trecho)
    {
        if (trecho.Valido && _commit.Length > 0 && _pedido is { } pedido && Entradas.SelectedItem is EntradaDaArvore { Arquivo: true } arquivo)
            _janelas.Abrir(JanelaHistoricoDoArquivo.IdDasLinhas, new PedidoDeArquivoGit(pedido.Projeto, _commit, arquivo.Caminho, Trecho: trecho));
    }

    // Histórico e blame abrem numa janela própria (Monaco, no tema do editor), na revisão aberta aqui.
    void AbrirConsulta(string janela)
    {
        if (_pedido is { } pedido && Entradas.SelectedItem is EntradaDaArvore { Arquivo: true } arquivo)
            _janelas.Abrir(janela, new PedidoDeArquivoGit(pedido.Projeto, _commit, arquivo.Caminho));
    }

    async void AoComparar(object sender, RoutedEventArgs e)
    {
        if (_pedido is not { } pedido || Entradas.SelectedItem is not EntradaDaArvore { Arquivo: true } arquivo) return;
        var alvo = RevisaoComparada.Text.Trim();
        if (alvo.Length == 0)
        {
            Status.Text = Textos.Ler("ExploradorEscolhaComparacao");
            RevisaoComparada.Focus();
            return;
        }
        var leitura = _leitura;
        var commit = await _git.ResolverAsync(pedido.Projeto.Caminho, alvo);
        if (leitura != _leitura) return;
        if (!commit.EhOk)
        {
            Status.Text = commit.Erro.ToString();
            return;
        }
        if (commit.Valor == _commit)
        {
            Status.Text = Textos.Ler("ExploradorRevisaoIgual");
            return;
        }
        AbrirDiff(new(pedido.Projeto.Caminho, arquivo.Caminho, new(commit.Valor, _commit)));
    }

    void AbrirDiff(AlvoDoDiff alvo) => _diff.AbrirAsync(alvo, this).SemEsperar();

    void AoDiffDoReflog(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido && Entradas.SelectedItem is EntradaDoReflog evento)
            AbrirDiff(new(pedido.Projeto.Caminho, Revisoes: new(evento.Hash)));
    }

    void AoExplorarCommit(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido && Entradas.SelectedItem is EntradaDoReflog evento)
            _janelas.Abrir(Id, new PedidoExploradorGit(pedido.Projeto, evento.Hash));
    }

    async void AoRecuperar(object sender, RoutedEventArgs e)
    {
        if (sender is not Button botao || _pedido is not { } pedido || Entradas.SelectedItem is not EntradaDoReflog evento) return;
        var nome = NovaBranch.Text.Trim();
        if (nome.Length == 0 || _coordenador.EmAndamento) return;
        botao.IsEnabled = false;
        try
        {
            if (!await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("ExplorCriarRecuperacao"), Textos.Formatar("ExplorCriarEm", nome, evento.Hash), [pedido.Projeto.Nome]))) return;
            if (_coordenador.EmAndamento || _pedido != pedido) return;
            var resultado = await _git.CriarBranchAsync(pedido.Projeto.Caminho, nome, evento.Hash);
            if (_pedido == pedido) Status.Text = resultado.EhOk ? Textos.Formatar("ExploradorBranchCriada", nome) : resultado.Erro.ToString();
        }
        finally
        {
            botao.IsEnabled = true;
        }
    }
}
