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

public sealed record PedidoExploradorGit(Projeto Projeto, string Revisao = "HEAD", bool Reflog = false);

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
        _previa = new PreviaNoTemaDoEditor(Conteudo, MolduraDoConteudo, temaDoEditor);
        _previa.Mudou += () => { if (_realce is not null) _realce.Sintaxe = _previa.Sintaxe; };
        LigarBusca();
        Loaded += async (_, _) => await RecarregarAsync();
        Closed += (_, _) => { _leitura++; _previa.Desligar(); };
    }

    readonly PreviaNoTemaDoEditor _previa;

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoExploradorGit pedido) return;
        _pedido = pedido;
        Revisao.Text = pedido.Revisao;
        RevisaoComparada.Text = "";
        Revisao.ItemsSource = RevisaoComparada.ItemsSource = null;
        Title = $"{(pedido.Reflog ? "Reflog" : "Explorador do repositório")} · {pedido.Projeto.Nome}";
        BarraArvore.Visibility = pedido.Reflog ? Visibility.Collapsed : Visibility.Visible;
        BarraReflog.Visibility = pedido.Reflog ? Visibility.Visible : Visibility.Collapsed;
        BuscaDeArquivo.Visibility = pedido.Reflog ? Visibility.Collapsed : Visibility.Visible;
        if (!pedido.Reflog) _ = CarregarSugestoesAsync(pedido);
        if (IsLoaded) _ = RecarregarAsync();
    }

    async Task CarregarSugestoesAsync(PedidoExploradorGit pedido)
    {
        var revisoes = await _sugestoes.RevisoesAsync([pedido.Projeto]);
        if (ReferenceEquals(_pedido, pedido)) Revisao.ItemsSource = RevisaoComparada.ItemsSource = revisoes;
    }

    async Task RecarregarAsync()
    {
        if (_pedido is not { } pedido) return;
        Entradas.ItemsSource = null;
        _pastas.Clear();
        var leitura = ++_leitura;
        MostrarTexto("");
        Status.Text = "Carregando…";
        var repo = pedido.Projeto.Caminho;
        if (pedido.Reflog)
        {
            var reflog = await _git.ReflogAsync(repo);
            if (leitura != _leitura) return;
            if (reflog.EhOk) Entradas.ItemsSource = reflog.Valor;
            Status.Text = reflog.EhOk ? $"{reflog.Valor.Count} entradas recentes de HEAD" : reflog.Erro.ToString();
            return;
        }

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
        _ = CarregarArquivosAsync(repo, _commit);
        await ListarAsync();
    }

    async Task ListarAsync()
    {
        if (_pedido is not { } pedido || !_pastas.TryPeek(out var pasta)) return;
        Entradas.ItemsSource = null;
        var leitura = ++_leitura;
        MostrarTexto("Selecione um arquivo para abrir a prévia.");
        var lista = await _git.ListarAsync(pedido.Projeto.Caminho, pasta.Objeto, pasta.Pasta);
        if (leitura != _leitura) return;
        if (lista.EhOk) Entradas.ItemsSource = lista.Valor;
        Status.Text = lista.EhOk ? $"Visualizando {_revisaoAberta} ({_commit[..10]}) · /{pasta.Pasta}" : lista.Erro.ToString();
    }

    async void AoSelecionar(object sender, SelectionChangedEventArgs e)
    {
        AcoesDoArquivo.IsEnabled = Entradas.SelectedItem is EntradaDaArvore { Arquivo: true };
        if (_pedido is not { } pedido || Entradas.SelectedItem is null) return;
        var leitura = ++_leitura;
        if (Entradas.SelectedItem is EntradaDoReflog evento)
        {
            MostrarTexto($"{evento.Hash}\n{evento.Seletor}\n\n{evento.Descricao}");
            return;
        }
        var entrada = (EntradaDaArvore)Entradas.SelectedItem;
        MostrarTexto(entrada.Caminho);
        if (!entrada.Arquivo) return;
        var conteudo = await _git.LerArquivoAsync(pedido.Projeto.Caminho, entrada);
        if (leitura != _leitura) return;
        if (!conteudo.EhOk) MostrarTexto(conteudo.Erro.ToString());
        else MostrarArquivo(entrada, conteudo.Valor);
    }

    void MostrarArquivo(EntradaDaArvore entrada, byte[] bytes)
    {
        if (Path.GetExtension(entrada.Nome).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
        {
            try
            {
                Imagem.Source = PainelPrevia.DecodificarPrevia(bytes);
                AreaImagem.Visibility = Visibility.Visible;
                Conteudo.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or ArgumentException)
            {
                MostrarTexto("Não foi possível exibir esta imagem.");
            }
        }
        else MostrarTexto(Codificacoes.Binario(bytes) ? "Arquivo binário." : Codificacoes.Texto(bytes, Codificacoes.Detectar(bytes)), entrada.Nome);
    }

    void MostrarTexto(string texto, string? arquivo = null)
    {
        AreaImagem.Visibility = Visibility.Collapsed;
        AreaConsulta.Visibility = Visibility.Collapsed;
        Imagem.Source = null;
        Conteudo.Visibility = Visibility.Visible;
        TrocarRealce(null);
        Conteudo.Text = texto;
        Conteudo.ScrollToHome();
        if (arquivo is not null && texto.Length <= LimiteDoRealce && PaletaDeSintaxe.Resolver(arquivo, "Automática") is { } definicao)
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
    async void AoHistorico(object sender, RoutedEventArgs e) => await MostrarConsultaAsync(false);
    async void AoBlame(object sender, RoutedEventArgs e) => await MostrarConsultaAsync(true);

    async Task MostrarConsultaAsync(bool blame)
    {
        if (_pedido is not { } pedido || Entradas.SelectedItem is not EntradaDaArvore { Arquivo: true } arquivo) return;
        var leitura = ++_leitura;
        MostrarTexto("Carregando…");
        var repo = pedido.Projeto.Caminho;
        var resultado = await (blame ? _git.BlameAsync(repo, _commit, arquivo.Caminho) : _git.HistoricoAsync(repo, _commit, arquivo.Caminho));
        if (leitura != _leitura) return;
        if (!resultado.EhOk || resultado.Valor.Count == 0)
        {
            MostrarTexto(resultado.EhOk ? "Nenhum resultado para o arquivo nesta revisão." : resultado.Erro.ToString());
            return;
        }
        Conteudo.Visibility = Visibility.Collapsed;
        Consulta.ItemsSource = resultado.Valor;
        Consulta.SelectedIndex = 0;
        AreaConsulta.Visibility = Visibility.Visible;
    }

    void AoSelecionarConsulta(object sender, SelectionChangedEventArgs e) =>
        DiffDaConsulta.IsEnabled = Consulta.SelectedItem is LinhaDeConsultaDeArquivo { Hash.Length: > 0 };

    void AoDiffDaConsulta(object sender, RoutedEventArgs e) => AbrirDiffDaConsulta();

    void AoDuploCliqueConsulta(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(Consulta, origem) is ListBoxItem)
            AbrirDiffDaConsulta();
    }

    void AoTeclaNaConsulta(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        AbrirDiffDaConsulta();
    }

    void AbrirDiffDaConsulta()
    {
        if (_pedido is { } pedido && Consulta.SelectedItem is LinhaDeConsultaDeArquivo { Hash.Length: > 0 } linha)
            AbrirDiff(new(pedido.Projeto.Caminho, Revisoes: new(linha.Hash)));
    }

    async void AoComparar(object sender, RoutedEventArgs e)
    {
        if (_pedido is not { } pedido || Entradas.SelectedItem is not EntradaDaArvore { Arquivo: true } arquivo) return;
        var alvo = RevisaoComparada.Text.Trim();
        if (alvo.Length == 0)
        {
            Status.Text = "Escolha uma branch, tag ou commit no campo de comparação.";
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
            Status.Text = "A revisão de comparação aponta para o commit que já está aberto. Escolha outra revisão.";
            return;
        }
        AbrirDiff(new(pedido.Projeto.Caminho, arquivo.Caminho, new(commit.Valor, _commit)));
    }

    void AbrirDiff(AlvoDoDiff alvo) => _ = _diff.AbrirAsync(alvo, this);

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
            if (!await _dialogos.ConfirmarAsync(new Previa("Criar branch de recuperação", $"Criar {nome} em {evento.Hash}?", [pedido.Projeto.Nome]))) return;
            if (_coordenador.EmAndamento || _pedido != pedido) return;
            var resultado = await _git.CriarBranchAsync(pedido.Projeto.Caminho, nome, evento.Hash);
            if (_pedido == pedido) Status.Text = resultado.EhOk ? $"Branch {nome} criada." : resultado.Erro.ToString();
        }
        finally
        {
            botao.IsEnabled = true;
        }
    }
}
