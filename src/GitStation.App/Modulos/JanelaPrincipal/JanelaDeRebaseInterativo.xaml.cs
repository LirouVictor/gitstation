using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed record PedidoDeRebaseVisual(Projeto Projeto, PlanoDoRebaseInterativo Plano);

public sealed record OpcaoDeRebase(AcaoDoRebaseInterativo Acao, string Rotulo);

public sealed class LinhaDeRebase(CommitResumido commit) : ObservableObject
{
    static readonly IReadOnlyList<OpcaoDeRebase> Acoes =
    [
        new(AcaoDoRebaseInterativo.Pick, Textos.Ler("RebaseAcaoManter")),
        new(AcaoDoRebaseInterativo.Edit, Textos.Ler("RebaseAcaoEditar")),
        new(AcaoDoRebaseInterativo.Squash, Textos.Ler("RebaseAcaoSquash")),
        new(AcaoDoRebaseInterativo.Fixup, Textos.Ler("RebaseAcaoFixup")),
        new(AcaoDoRebaseInterativo.Drop, Textos.Ler("RebaseAcaoDescartar")),
    ];

    OpcaoDeRebase _opcao = Acoes[0];
    string _efeito = "";

    public CommitResumido Commit { get; } = commit;
    public static IReadOnlyList<OpcaoDeRebase> Opcoes => Acoes;
    public OpcaoDeRebase Opcao { get => _opcao; set => SetProperty(ref _opcao, value); }
    public string Efeito { get => _efeito; set => SetProperty(ref _efeito, value); }
}

public partial class JanelaDeRebaseInterativo : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "git.plano-de-rebase";
    readonly ObservableCollection<LinhaDeRebase> _linhas = [];
    readonly JanelaDiff.Fabrica _diff;
    readonly IServicoDeDialogos _dialogos;
    PedidoDeRebaseVisual? _pedido;

    public JanelaDeRebaseInterativo(ContextoDeJanela contexto, JanelaDiff.Fabrica diff, IServicoDeDialogos dialogos) : base(contexto)
    {
        _diff = diff;
        _dialogos = dialogos;
        InitializeComponent();
        Commits.ItemsSource = _linhas;
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeRebaseVisual pedido) return;
        _pedido = pedido;
        Branch.Text = $"{pedido.Projeto.Nome} · {pedido.Plano.Branch}";
        foreach (var commit in pedido.Plano.Commits)
        {
            var linha = new LinhaDeRebase(commit);
            linha.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(LinhaDeRebase.Opcao)) AtualizarPlano(); };
            _linhas.Add(linha);
        }
        Commits.SelectedIndex = 0;
        AtualizarPlano();
    }

    void AoSelecionar(object sender, RoutedEventArgs e) => AtualizarSelecao();

    void AtualizarSelecao()
    {
        var indice = Commits.SelectedIndex;
        Subir.IsEnabled = indice > 0;
        Descer.IsEnabled = indice >= 0 && indice + 1 < _linhas.Count;
        VerDiff.IsEnabled = indice >= 0;
    }

    void AoSubir(object sender, RoutedEventArgs e) => Mover(-1);
    void AoDescer(object sender, RoutedEventArgs e) => Mover(1);

    void Mover(int sentido)
    {
        var indice = Commits.SelectedIndex;
        var destino = indice + sentido;
        if (indice < 0 || destino < 0 || destino >= _linhas.Count) return;
        var linha = _linhas[indice];
        _linhas.Move(indice, destino);
        Commits.SelectedItem = linha;
        Commits.ScrollIntoView(linha);
        AtualizarSelecao();
        AtualizarPlano();
    }

    async void AoVerDiff(object sender, RoutedEventArgs e)
    {
        if (_pedido is { } pedido && Commits.SelectedItem is LinhaDeRebase linha)
            await _diff.AbrirAsync(new(pedido.Projeto.Caminho, Revisoes: new(linha.Commit.Hash)), this, modal: true);
    }

    string TextoDoPlano() => string.Join('\n', _linhas.Select(l => $"{l.Opcao.Acao} {l.Commit.Hash}"));

    void AtualizarPlano()
    {
        if (_pedido is null) return;
        var validacao = GitAvancado.InterpretarPlano(TextoDoPlano(), _pedido.Plano);
        var destinos = DestinosDeCombinacao(_linhas);
        foreach (var linha in _linhas)
            linha.Efeito = destinos.GetValueOrDefault(linha) ?? "";
        Revisar.IsEnabled = validacao.EhOk;
        Estado.Text = validacao.EhOk ? $"{_linhas.Count} commits no plano" : validacao.Erro.Causa;
    }

    internal static Dictionary<LinhaDeRebase, string> DestinosDeCombinacao(IEnumerable<LinhaDeRebase> linhas)
    {
        LinhaDeRebase? destino = null;
        var efeitos = new Dictionary<LinhaDeRebase, string>();
        foreach (var linha in linhas)
        {
            switch (linha.Opcao.Acao)
            {
                case AcaoDoRebaseInterativo.Squash or AcaoDoRebaseInterativo.Fixup:
                    efeitos[linha] = destino is null ? Textos.Ler("InterativoMova")
                        : Textos.Formatar("InterativoCombina", destino.Commit.Curto, destino.Commit.Assunto);
                    break;
                case AcaoDoRebaseInterativo.Drop:
                    efeitos[linha] = Textos.Ler("InterativoSai");
                    break;
                default:
                    destino = linha;
                    break;
            }
        }
        return efeitos;
    }

    async void AoRevisar(object sender, RoutedEventArgs e)
    {
        if (!Revisar.IsEnabled || _pedido is not { } pedido) return;
        var texto = TextoDoPlano();
        var itens = _linhas.Select(l => $"{l.Opcao.Rotulo} · {l.Commit.Curto} · {l.Commit.Assunto}"
            + (l.Efeito.Length > 0 ? $" ({l.Efeito})" : "")).ToArray();
        if (!await _dialogos.ConfirmarAsync(new(Textos.Ler("InterativoExecutar"),
            Textos.Formatar("InterativoReescrever", pedido.Plano.Branch), itens) { Destrutiva = true })) return;
        Resultado = texto;
        Close();
    }
}
