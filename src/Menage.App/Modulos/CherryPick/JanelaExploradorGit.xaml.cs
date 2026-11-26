using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Menage.App.Controles;
using Menage.App.Modulos.Diff;
using Menage.Core;
using Menage.Core.Diff;
using Menage.Core.Historico;
using Menage.Core.Interacao;
using Menage.Core.Operacoes;
using Menage.Core.Projetos;

namespace Menage.App.Modulos.CherryPick;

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
    readonly Stack<(string Objeto, string Pasta)> _pastas = new();
    PedidoExploradorGit? _pedido;
    string _commit = "";
    int _leitura;

    public JanelaExploradorGit(ContextoDeJanela contexto, ExploradorGit git, JanelaDiff.Fabrica diff,
        IServicoDeDialogos dialogos, IServicoDeJanelas janelas, CoordenadorDeOperacoes coordenador) : base(contexto)
    {
        (_git, _diff, _dialogos, _coordenador) = (git, diff, dialogos, coordenador);
        _janelas = janelas;
        InitializeComponent();
        Loaded += async (_, _) => await RecarregarAsync();
        Closed += (_, _) => _leitura++;
    }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoExploradorGit pedido) return;
        _pedido = pedido;
        Revisao.Text = pedido.Revisao;
        Title = $"{(pedido.Reflog ? "Reflog" : "Explorador do repositório")} · {pedido.Projeto.Nome}";
        BarraArvore.Visibility = pedido.Reflog ? Visibility.Collapsed : Visibility.Visible;
        BarraReflog.Visibility = pedido.Reflog ? Visibility.Visible : Visibility.Collapsed;
        if (IsLoaded) _ = RecarregarAsync();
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
        var commit = await _git.ResolverAsync(repo, revisao);
        if (leitura != _leitura) return;
        if (!commit.EhOk)
        {
            Status.Text = commit.Erro.ToString();
            return;
        }
        _commit = commit.Valor;
        _pastas.Push((_commit, ""));
        await ListarAsync();
    }

    async Task ListarAsync()
    {
        if (_pedido is not { } pedido || !_pastas.TryPeek(out var pasta)) return;
        Entradas.ItemsSource = null;
        var leitura = ++_leitura;
        MostrarTexto("");
        var lista = await _git.ListarAsync(pedido.Projeto.Caminho, pasta.Objeto, pasta.Pasta);
        if (leitura != _leitura) return;
        if (lista.EhOk) Entradas.ItemsSource = lista.Valor;
        Status.Text = lista.EhOk ? $"{_commit[..10]}  /{pasta.Pasta}" : lista.Erro.ToString();
    }

    async void AoSelecionar(object sender, SelectionChangedEventArgs e)
    {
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
                Imagem.Source = PainelDiff.DecodificarPrevia(bytes);
                AreaImagem.Visibility = Visibility.Visible;
                Conteudo.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or ArgumentException)
            {
                MostrarTexto("Não foi possível exibir esta imagem.");
            }
        }
        else MostrarTexto(Codificacoes.Binario(bytes) ? "Arquivo binário." : Codificacoes.Texto(bytes, Codificacoes.Detectar(bytes)));
    }

    void MostrarTexto(string texto)
    {
        AreaImagem.Visibility = Visibility.Collapsed;
        Imagem.Source = null;
        Conteudo.Visibility = Visibility.Visible;
        Conteudo.Text = texto;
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
        if (leitura == _leitura) MostrarTexto(resultado.EhOk ? resultado.Valor.Texto : resultado.Erro.ToString());
    }

    async void AoComparar(object sender, RoutedEventArgs e)
    {
        if (_pedido is not { } pedido || Entradas.SelectedItem is not EntradaDaArvore { Arquivo: true } arquivo) return;
        var alvo = RevisaoComparada.Text.Trim();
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
        var janela = _diff.CriarRevisoes(pedido.Projeto.Caminho, new(commit.Valor, _commit), arquivo.Caminho);
        ServicoDeJanelas.CentralizarNaDona(janela, this);
        janela.Show();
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
