using GitStation.App.Localizacao;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Uma linha da grade do histórico do arquivo.</summary>
public sealed record LinhaDoHistoricoDoArquivo(CommitDoArquivo Commit, string Quando, string Data)
{
    public string Mais => Commit.Adicionadas is { } n ? $"+{n}" : "";

    public string Menos => Commit.Removidas is { } n ? $"−{n}" : "";

    public string DicaDasLinhas => Commit.Adicionadas is null ? Textos.Ler("HistoricoArquivoSemContagem")
        : $"{Plural.De(Commit.Adicionadas.Value, "LinhasAdicionadas")}, {Plural.De(Commit.Removidas ?? 0, "LinhasRemovidas")}";

    /// <summary>Vazio quando o nome é o de hoje; "renomeado de X" no commit do renome; o nome antigo nos commits de antes dele.</summary>
    public string Renome { get; init; } = "";

    public CommitDasLinhas? Trecho { get; init; }

    public static IReadOnlyList<LinhaDoHistoricoDoArquivo> Montar(IReadOnlyList<CommitDoArquivo> commits, string caminhoAtual, DateTimeOffset agora) =>
        [.. commits.Select(c => new LinhaDoHistoricoDoArquivo(c, DataRelativa.Texto(c.Data, agora),
            c.Data.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        {
            Renome = c.CaminhoAnterior is { } antigo ? Textos.Formatar("HistRenomeadoDe", Path.GetFileName(antigo))
                : c.Caminho != caminhoAtual ? Path.GetFileName(c.Caminho) : "",
        })];

    /// <summary>O arquivo como o diff de revisões espera: nome no commit, nome no pai (renome) e o tipo pela letra do git.</summary>
    public ArquivoAlterado Arquivo => new(Commit.Caminho, Commit.Status switch
    {
        'A' => TipoAlteracao.Adicionado,
        'D' => TipoAlteracao.Excluido,
        'R' => TipoAlteracao.Renomeado,
        _ => TipoAlteracao.Modificado,
    }, Commit.CaminhoAnterior);
}

/// <summary>
/// Commits que mexeram num arquivo (seguindo renomes) com o diff do arquivo no commit escolhido, no Monaco. Daqui abre o arquivo
/// naquela revisão no Explorador, o blame naquela revisão e o diff do commit inteiro.
/// </summary>
public partial class JanelaHistoricoDoArquivo : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.historico-do-arquivo";
    public const string IdDasLinhas = "git.historico-das-linhas";

    readonly ExploradorGit _git;
    readonly ServicoDiff _servicoDiff;
    readonly JanelaDiff.Fabrica _diff;
    readonly IServicoDeJanelas _janelas;
    readonly LeituraDePrevia _leituraDaPrevia = new();
    readonly LeituraDePrevia _leituraDoHistorico = new();
    readonly DispatcherTimer _pausaDaBusca = new() { Interval = TimeSpan.FromMilliseconds(150) };
    PedidoDeArquivoGit? _pedido;
    const int Pagina = 500;
    int _limite = Pagina;
    LinhaDoHistoricoDoArquivo[] _linhasCarregadas = [];
    int _leitura;
    bool _alturaInicialAjustada;

    async void AoCarregarAnteriores(object sender, RoutedEventArgs e)
    {
        _limite += Pagina;
        await CarregarAsync();
    }
    public JanelaHistoricoDoArquivo(ContextoDeJanela contexto, ExploradorGit git, ServicoDiff servicoDiff, JanelaDiff.Fabrica diff,
        IServicoDeJanelas janelas, PreferenciasDaJanelaServico? preferencias = null, Diff.Monaco.ServicoDoTemaDoEditor? temaDoEditor = null)
        : base(contexto)
    {
        (_git, _servicoDiff, _diff, _janelas) = (git, servicoDiff, diff, janelas);
        InitializeComponent();
        Monaco.LigarTemaDoEditor(temaDoEditor);
        Monaco.LigarPreferencias(preferencias);
        Monaco.PermiteEditar = false;
        Monaco.PediuHistoricoDeLinhas += (revisao, caminho, trecho) =>
        {
            if (_pedido is { } pedido)
                _janelas.Abrir(IdDasLinhas, new PedidoDeArquivoGit(pedido.Projeto, revisao, caminho, Trecho: trecho));
        };
        _pausaDaBusca.Tick += (_, _) =>
        {
            _pausaDaBusca.Stop();
            AplicarBusca(Selecionada?.Commit.Hash);
        };
        Loaded += async (_, _) => await CarregarAsync();
        Closed += (_, _) =>
        {
            _pausaDaBusca.Stop();
            _leitura++;
            _leituraDoHistorico.Cancelar();
            _leituraDaPrevia.Cancelar();
        };
    }

    internal IReadOnlyList<LinhaDoHistoricoDoArquivo> Linhas => Commits.ItemsSource as IReadOnlyList<LinhaDoHistoricoDoArquivo> ?? [];

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeArquivoGit pedido) return;
        _limite = Pagina;
        _pedido = pedido;
        var nome = Path.GetFileName(pedido.Caminho);
        Title = $"{(pedido.Trecho is null ? Textos.Ler("InterfaceHistoricoDoArquivo") : Textos.Ler("HistoricoDasLinhas"))} · {nome} · {pedido.Projeto.Nome}";
        NomeDoArquivo.Text = nome;
        CaminhoDoArquivo.Text = Textos.Formatar("HistoricoArquivoAteRevisao", pedido.Caminho, pedido.Projeto.Nome, Curta(pedido.Revisao))
            + (pedido.Lado is null ? "" : $"   •   {pedido.Lado}");
        ColunaDeContagem.Visibility = pedido.Trecho is null ? Visibility.Visible : Visibility.Collapsed;
        if (pedido.Trecho is { } trecho)
        {
            CaminhoDoArquivo.Text += $"   •   {trecho.Rotulo}";
            Monaco.PrepararRealceDaBusca();
        }
        Commits.DescricaoVazia = pedido.Trecho is null ? Textos.Ler("HistoricoArquivoForaDaRevisao") : Textos.Ler("HistoricoSemCommitsDasLinhas");
        if (IsLoaded) CarregarAsync().SemEsperar();
    }

    internal Task CarregarAsync() => _leituraDoHistorico.LerAsync(CarregarAsync);

    async Task CarregarAsync(CancellationToken cancelar)
    {
        if (_pedido is not { } pedido) return;
        _pausaDaBusca.Stop();
        _leituraDaPrevia.Cancelar();
        var leitura = ++_leitura;
        Ficha.Text = Textos.Ler("Carregando");
        var selecionado = Selecionada?.Commit.Hash;
        Anteriores.Visibility = Visibility.Collapsed;
        _linhasCarregadas = [];
        Commits.ItemsSource = null;
        MostrarMensagem(pedido.Trecho is null ? Textos.Ler("HistoricoArquivoLendo") : Textos.Ler("HistoricoLinhasRastreando"));
        var historico = await LerHistoricoAsync(pedido, cancelar);
        if (cancelar.IsCancellationRequested || leitura != _leitura) return;
        if (!historico.EhOk)
        {
            Ficha.Text = Textos.Ler("HistoricoArquivoSemHistorico");
            MostrarMensagem(Textos.Formatar("HistoricoArquivoErro", historico.Erro));
            return;
        }
        var temMais = historico.Valor.Count > _limite;
        Anteriores.Visibility = temMais ? Visibility.Visible : Visibility.Collapsed;
        var linhas = historico.Valor.Take(_limite).ToArray();
        var renomes = linhas.Count(l => l.Commit.Renomeou);
        Ficha.Text = (temMais ? Textos.Formatar("HistoricoArquivoMaisRecentes", _limite) : Plural.De(linhas.Length, "Commits"))
            + (renomes == 0 ? "" : "   •   " + Plural.De(renomes, "Renomes"));
        _linhasCarregadas = linhas;
        AjustarAlturaInicial(linhas.Length);
        AplicarBusca(selecionado);
    }

    void AoBuscar(object sender, TextChangedEventArgs e)
    {
        if (_linhasCarregadas.Length == 0) return;
        _pausaDaBusca.Stop();
        _pausaDaBusca.Start();
    }

    void AplicarBusca(string? selecionado)
    {
        var linhas = FiltrarCommits(_linhasCarregadas, Busca.Text);
        Commits.DescricaoVazia = Textos.Ler(linhas.Count == 0 && _linhasCarregadas.Length > 0
            ? "HistoricoArquivoBuscaSemResultados"
            : _pedido?.Trecho is null ? "HistoricoArquivoForaDaRevisao" : "HistoricoSemCommitsDasLinhas");
        var anterior = Selecionada;
        var atual = linhas.FirstOrDefault(l => l.Commit.Hash == selecionado) ?? (linhas.Count > 0 ? linhas[0] : null);

        Commits.SelectionChanged -= AoSelecionar;
        Commits.ItemsSource = linhas;
        Commits.SelectedItem = atual;
        Commits.SelectionChanged += AoSelecionar;

        if (!ReferenceEquals(anterior, atual))
            AtualizarPreviaAsync().SemEsperar();

        if (linhas.Count == 0)
            MostrarMensagem(Commits.DescricaoVazia ?? Textos.Ler("HistNenhumCommit"));
    }

    internal static IReadOnlyList<LinhaDoHistoricoDoArquivo> FiltrarCommits(IReadOnlyList<LinhaDoHistoricoDoArquivo> linhas, string busca)
    {
        var termo = busca.Trim();
        return termo.Length == 0 ? linhas : [.. linhas.Where(l => l.Commit.CorrespondeABusca(termo))];
    }

    void AjustarAlturaInicial(int quantidade)
    {
        if (_alturaInicialAjustada) return;
        var disponivel = LinhaDaLista.ActualHeight + LinhaDoDiff.ActualHeight;
        if (disponivel <= 0) return;
        _alturaInicialAjustada = true;
        var alturaDaLinha = (double)Commits.FindResource("Altura.Linha");
        var altura = AlturaInicialDaLista(quantidade, alturaDaLinha, disponivel, LinhaDaLista.MinHeight);
        LinhaDaLista.Height = new(altura, GridUnitType.Star);
        LinhaDoDiff.Height = new(Math.Max(1, disponivel - altura), GridUnitType.Star);
    }

    internal static double AlturaInicialDaLista(int quantidade, double alturaDaLinha, double disponivel, double minima) =>
        Math.Clamp((quantidade + 1) * alturaDaLinha + 8, minima, Math.Max(minima, disponivel * 0.4));

    async Task<Core.Resultado<IReadOnlyList<LinhaDoHistoricoDoArquivo>>> LerHistoricoAsync(PedidoDeArquivoGit pedido, CancellationToken cancelar)
    {
        var agora = DateTimeOffset.Now;
        if (pedido.Trecho is not { } trecho)
        {
            var historico = await _git.HistoricoDoArquivoAsync(pedido.Projeto.Caminho, pedido.Revisao, pedido.Caminho, _limite + 1, cancelar);
            return historico.Mapear(itens => LinhaDoHistoricoDoArquivo.Montar(itens, pedido.Caminho, agora));
        }
        var linhas = await _git.HistoricoDeLinhasAsync(pedido.Projeto.Caminho, pedido.Revisao, pedido.Caminho, trecho, _limite + 1, cancelar);
        return linhas.Mapear<IReadOnlyList<LinhaDoHistoricoDoArquivo>>(itens =>
            [.. LinhaDoHistoricoDoArquivo.Montar([.. itens.Select(i => i.Commit)], pedido.Caminho, agora)
                .Zip(itens, (linha, item) => linha with { Trecho = item })]);
    }

    void AoSelecionar(object sender, SelectionChangedEventArgs e) => AtualizarPreviaAsync().SemEsperar();

    async Task AtualizarPreviaAsync()
    {
        AcoesDoCommit.IsEnabled = Commits.SelectedItem is LinhaDoHistoricoDoArquivo;
        if (Commits.SelectedItem is LinhaDoHistoricoDoArquivo linha) await MostrarDiffAsync(linha);
        else _leituraDaPrevia.Cancelar();
    }

    internal Task MostrarDiffAsync(LinhaDoHistoricoDoArquivo linha) => _pedido is { } pedido
        ? _leituraDaPrevia.LerAsync(cancelar => MostrarDiffAsync(pedido, linha, cancelar)) : Task.CompletedTask;

    async Task MostrarDiffAsync(PedidoDeArquivoGit pedido, LinhaDoHistoricoDoArquivo linha, CancellationToken cancelar)
    {
        var revisoes = new RevisoesDoDiff(linha.Commit.Hash);
        Monaco.Configurar(_servicoDiff, pedido.Projeto.Caminho);
        Monaco.ConfigurarRevisoes(revisoes);
        var modelo = await _servicoDiff.MontarRevisoesAsync(pedido.Projeto.Caminho, linha.Arquivo, revisoes, cancelar);
        if (cancelar.IsCancellationRequested || !IsLoaded) return;
        if (!modelo.EhOk)
        {
            MostrarMensagem(Textos.Formatar("HistoricoArquivoErroDiff", modelo.Erro));
            return;
        }
        if (modelo.Valor.Motivo != SemTexto.Nao)
        {
            MostrarMensagem(Textos.Ler("HistoricoArquivoSemDiffDeTexto"));
            return;
        }
        // O WebView2 só inicia com o controle na tela.
        Monaco.Visibility = Visibility.Visible;
        Mensagem.Visibility = Visibility.Collapsed;
        var iniciou = await Monaco.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (!iniciou)
        {
            MostrarMensagem(JanelaDiff.SemMonaco);
            return;
        }
        Monaco.Mostrar(linha.Arquivo, modelo.Valor, trecho: linha.Trecho);
    }

    void MostrarMensagem(string texto)
    {
        Monaco.Limpar();
        Mensagem.Text = texto;
        Mensagem.Visibility = Visibility.Visible;
        Monaco.Visibility = Visibility.Collapsed;
    }

    static string Curta(string revisao) => revisao.Length >= 40 && revisao.All(Uri.IsHexDigit) ? revisao[..9] : revisao;

    LinhaDoHistoricoDoArquivo? Selecionada => Commits.SelectedItem as LinhaDoHistoricoDoArquivo;

    void AoAbrirNaRevisao(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido && Selecionada is { } linha)
            _janelas.Abrir(JanelaExploradorGit.Id, new PedidoExploradorGit(pedido.Projeto, linha.Commit.Hash, Arquivo: linha.Commit.Caminho));
    }

    void AoBlame(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido && Selecionada is { } linha)
            _janelas.Abrir(JanelaBlame.Id, new PedidoDeArquivoGit(pedido.Projeto, linha.Commit.Hash, linha.Commit.Caminho));
    }

    void AoCommitInteiro(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido && Selecionada is { } linha)
            _diff.AbrirAsync(new AlvoDoDiff(pedido.Projeto.Caminho, Revisoes: new(linha.Commit.Hash)), this).SemEsperar();
    }

    void AoDuploClique(object sender, MouseButtonEventArgs e) => AoCommitInteiro(sender, e);
}
