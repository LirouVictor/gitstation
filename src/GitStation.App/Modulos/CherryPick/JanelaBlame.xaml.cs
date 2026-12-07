using GitStation.App.Localizacao;
using System.IO;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Um arquivo numa revisão (blame e histórico do arquivo). <see cref="Linha"/> &gt; 0 leva o blame até ela.</summary>
/// <see cref="Lado"/>: o lado do conflito de onde veio o pedido (develop, feature/x...), mostrado junto do caminho.
public sealed record PedidoDeArquivoGit(Projeto Projeto, string Revisao, string Caminho, int Linha = 0, IntervaloDeLinhas? Trecho = null, string? Lado = null)
{
    internal string SufixoDoLado => Lado is null ? "" : $"   •   {Lado} ({Revisao})";
}

/// <summary>Blame de um arquivo no Monaco, no tema e na fonte do editor da Personalização.</summary>
public partial class JanelaBlame : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.blame";

    readonly ExploradorGit _git;
    readonly JanelaDiff.Fabrica _diff;
    readonly IServicoDeJanelas _janelas;
    readonly LeituraDePrevia _leituraDaPrevia = new();
    PedidoDeArquivoGit? _pedido;
    string _resumo = "";

    public JanelaBlame(ContextoDeJanela contexto, ExploradorGit git, JanelaDiff.Fabrica diff, IServicoDeJanelas janelas,
        Diff.Monaco.ServicoDoTemaDoEditor? temaDoEditor = null) : base(contexto)
    {
        (_git, _diff, _janelas) = (git, diff, janelas);
        InitializeComponent();
        Painel.LigarTemaDoEditor(temaDoEditor);
        Painel.PediuCommit += AoPedirCommit;
        Painel.Carregou += blocos => Ficha.Text = Juntar(_resumo, Core.Plural.De(blocos, "Blocos"));
        Loaded += async (_, _) => await CarregarAsync();
        Closed += (_, _) => _leituraDaPrevia.Cancelar();
    }

    internal PedidoDeArquivoGit? Pedido => _pedido;

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeArquivoGit pedido) return;
        _pedido = pedido;
        var nome = Path.GetFileName(pedido.Caminho);
        Title = Textos.Formatar("BlameTitulo", nome, pedido.Projeto.Nome);
        NomeDoArquivo.Text = nome;
        CaminhoDoArquivo.Text = $"{pedido.Caminho}   •   {pedido.Projeto.Nome}{pedido.SufixoDoLado}";
        if (IsLoaded) CarregarAsync().SemEsperar();
    }

    internal Task CarregarAsync() => _pedido is { } pedido
        ? _leituraDaPrevia.LerAsync(cancelar => CarregarAsync(pedido, cancelar)) : Task.CompletedTask;

    async Task CarregarAsync(PedidoDeArquivoGit pedido, CancellationToken cancelar)
    {
        Ficha.Text = Textos.Ler("Carregando");
        MostrarStatus(null);
        var blame = await _git.BlameAsync(pedido.Projeto.Caminho, pedido.Revisao, pedido.Caminho, cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!blame.EhOk)
        {
            Ficha.Text = Textos.Ler("BlameSem");
            MostrarStatus(Textos.Formatar("BlameErro", blame.Erro));
            return;
        }
        var commits = blame.Valor.Blocos.Select(b => b.Commit.Hash).Distinct().Count();
        _resumo = Resumo(pedido.Revisao, commits);
        Ficha.Text = Juntar(_resumo, Textos.Ler("Carregando"));
        if (Diff.Monaco.PainelBlameMonaco.TextoDoArquivo(blame.Valor.Conteudo) is not { } texto)
        {
            Ficha.Text = Curta(pedido.Revisao);
            MostrarStatus(Textos.Ler("BlameArquivoBinario"));
            return;
        }
        var iniciou = await Painel.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (!iniciou)
        {
            MostrarStatus(JanelaDiff.SemMonaco);
            return;
        }
        Painel.Mostrar(blame.Valor, texto, pedido.Linha);
    }

    void MostrarStatus(string? texto)
    {
        Status.Text = texto ?? "";
        Status.Visibility = texto is null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal static string Resumo(string revisao, int commits) => Juntar(Curta(revisao), Core.Plural.De(commits, "Commits"));

    internal static string Juntar(string antes, string depois) => $"{antes}   •   {depois}";

    static string Curta(string revisao) => revisao.Length >= 40 && revisao.All(Uri.IsHexDigit) ? revisao[..9] : revisao;

    void AoPedirCommit(string hash, string caminho, bool todos)
    {
        if (_pedido is not { } pedido) return;
        var repo = pedido.Projeto.Caminho;
        _diff.AbrirAsync(todos ? new AlvoDoDiff(repo, Revisoes: new(hash)) : new AlvoDoDiff(repo, caminho, new RevisoesDoDiff(hash)), this).SemEsperar();
    }

    void AoHistorico(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido) _janelas.Abrir(JanelaHistoricoDoArquivo.Id, pedido with { Linha = 0 });
    }

    void AoExplorador(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido) _janelas.Abrir(JanelaExploradorGit.Id, new PedidoExploradorGit(pedido.Projeto, pedido.Revisao, Arquivo: pedido.Caminho));
    }
}
