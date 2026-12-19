using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes.RebaseInterativo;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <param name="Previa">Plano novo a montar.</param>
/// <param name="EmAndamento">Rebase do app que ficou pela metade: a janela abre direto no acompanhamento.</param>
/// <param name="Plano">Plano já montado (atalho do histórico com "revisar"): a tela abre com ele, sem autosquash.</param>
public sealed record PedidoDoRebaseInterativo(Projeto Projeto, PreviaDoRebase? Previa, PlanoEmAndamento? EmAndamento = null,
    EditorDoPlano? Plano = null);

/// <summary>
/// Rebase interativo numa janela só: monta o plano (lista, ações, ordem, mensagens, texto), mostra como a branch fica e
/// acompanha a execução, parando em Editar, Break, conflito e comando que falhou. A lógica fica no Core
/// (<see cref="EditorDoPlano"/>, <see cref="ExecucaoDoRebase"/>); aqui só a tela.
/// </summary>
public partial class JanelaRebaseInterativo : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "git.rebase-interativo";
    readonly ExecucaoDoRebase _execucao;
    readonly ServicoDiff _servicoDiff;
    readonly JanelaConflito.Fabrica _conflitos;
    readonly IServicoDeDialogos _dialogos;
    readonly IServicoDeJanelas _janelas;
    readonly PreparoDoRebase _preparo;
    Projeto? _projeto;
    EditorDoPlano? _editor;
    IReadOnlyList<LinhaDoPlano> _linhas = [];
    bool _atualizando;

    public JanelaRebaseInterativo(ContextoDeJanela contexto, ExecucaoDoRebase execucao, ServicoDiff servicoDiff,
        JanelaConflito.Fabrica conflitos, IServicoDeDialogos dialogos, IServicoDeJanelas janelas, PreparoDoRebase preparo,
        PreferenciasDaJanelaServico? preferencias = null,
        ServicoDoTemaDoEditor? temaDoEditor = null) : base(contexto)
    {
        (_execucao, _servicoDiff, _conflitos, _dialogos, _janelas, _preparo) = (execucao, servicoDiff, conflitos, dialogos, janelas, preparo);
        InitializeComponent();
        BotoesDeAcao.ItemsSource = AcaoVisual.Todas;
        Monaco.LigarTemaDoEditor(temaDoEditor);
        Monaco.LigarPreferencias(preferencias);
        Monaco.AlterouArquivo += () => RecarregarArquivosDaEdicaoAsync().SemEsperar();
        Closed += (_, _) => _leituraDoDiff.Cancelar();
    }

    /// <summary>Depois que o rebase começa: onde ele está (para a Saída). Nulo se nada começou.</summary>
    public object? Resultado { get; private set; }

    internal string? Repositorio => _projeto?.Caminho;

    internal EditorDoPlano? Editor => _editor;

    internal IReadOnlyList<LinhaDoPlano> Linhas => _linhas;

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDoRebaseInterativo pedido) return;
        _projeto = pedido.Projeto;
        Monaco.Configurar(_servicoDiff, pedido.Projeto.Caminho);
        if (pedido.EmAndamento is { } emAndamento)
        {
            RetomarAsync(emAndamento).SemEsperar();
            return;
        }
        if (pedido.Previa is not { } previa) return;
        _editor = pedido.Plano ?? new EditorDoPlano(previa);
        _editor.Mudou += AoMudarPlano;
        Title = $"{Textos.Ler("InterfaceRebaseInterativo")} · {pedido.Projeto.Nome} · {previa.Plano.Branch}";
        Contexto.Text = Textos.Formatar("RebaseContexto", Curto(previa.Plano.Base), previa.Commits.Count);
        AvisoDePush.Visibility = previa.ExigePushForcado ? Visibility.Visible : Visibility.Collapsed;
        AvisoDePush.ToolTip = previa.ExigePushForcado
            ? Textos.Formatar("RebaseAvisoPushForcadoDica", string.Join(", ", previa.Remotas)) : null;
        NomeDoBackup.Text = $"backup/{previa.Plano.Branch.Replace('/', '-')}-rebase-…";
        var autosquash = _editor.TemMarcasDeAutosquash && pedido.Plano is null;
        Autosquash.Visibility = _editor.TemMarcasDeAutosquash ? Visibility.Visible : Visibility.Collapsed;
        Autosquash.IsChecked = autosquash;
        if (autosquash) _editor.Autosquash();
        AtualizarPlano([Math.Max(0, _editor.Passos.ToList().FindIndex(p => p.Acao != AcaoDoPasso.Pick))]);
    }

    /// <summary>Refaz as linhas a partir do editor e devolve a seleção (pelas posições pedidas, ou as de antes).</summary>
    void AtualizarPlano(IReadOnlyList<int>? selecionar)
    {
        if (_editor is not { } editor) return;
        var antes = selecionar ?? Selecionadas();
        var resultado = editor.Resultado;
        var porHash = editor.Previa.Commits.ToDictionary(c => c.Hash, StringComparer.Ordinal);
        _linhas = [.. editor.Passos.Select((p, i) => new LinhaDoPlano(i, p, porHash.GetValueOrDefault(p.Hash), MensagemDaLinha(p, resultado, porHash),
            p.EhCommit && editor.Previa.EhDeFora(p.Hash)))];
        _atualizando = true;
        Lista.ItemsSource = _linhas;
        // As linhas são records (igualdade por valor): a lista nova pode "manter" a seleção antiga por igualdade.
        Lista.UnselectAll();
        foreach (var i in antes.Where(i => i >= 0 && i < _linhas.Count)) Lista.SelectedItems.Add(_linhas[i]);
        if (Lista.SelectedItems.Count > 0) Lista.ScrollIntoView(Lista.SelectedItems[0]);
        _atualizando = false;

        Finais.ItemsSource = resultado.Commits.Select((c, i) => Final(c, i + 1)).ToList();
        ContagemFinal.Text = $"{editor.Previa.Plano.Commits.Count} → {resultado.Commits.Count}";
        Descartados.Text = resultado.Descartados.Count == 0 ? ""
            : Textos.Formatar("RebaseForaDoResultado", string.Join(", ", resultado.Descartados.Select(h => porHash[h].Curto)));
        var erro = editor.Erro;
        Iniciar.IsEnabled = erro is null;
        Resumo.Text = erro?.Causa ?? Textos.Formatar("RebaseResumo", editor.Previa.Plano.Commits.Count, resultado.Commits.Count);
        Resumo.ToolTip = Resumo.Text;
        Desfazer.IsEnabled = editor.PodeDesfazer;
        Refazer.IsEnabled = editor.PodeRefazer;
        AtualizarSelecao();
    }

    static string MensagemDaLinha(PassoDoPlano passo, ResultadoDoPlano resultado, Dictionary<string, Core.Historico.CommitResumido> porHash)
    {
        if (!passo.EhCommit || !porHash.TryGetValue(passo.Hash, out var commit)) return "";
        var final = resultado.Commits.FirstOrDefault(c => c.Hash == passo.Hash);
        return passo.Acao == AcaoDoPasso.Reword && final is { MensagemMudou: true } ? PrimeiraLinha(final.Mensagem) : commit.Assunto;
    }

    static LinhaFinal Final(CommitFinal commit, int numero)
    {
        var (nota, tom) = commit switch
        {
            { ParaParaEditar: true } => (Textos.Ler("RebaseNotaParaEditar"), TomDeCor.Amarelo),
            { Juntos.Count: > 0 } => (Textos.Formatar("RebaseNotaJuntos", commit.Juntos.Count), TomDeCor.Verde),
            { MensagemMudou: true } => (Textos.Ler("RebaseNotaMensagemNova"), TomDeCor.Roxo),
            _ => ("", TomDeCor.Neutro),
        };
        return new(numero, commit.Mensagem, nota, tom);
    }

    List<int> Selecionadas() => [.. Lista.SelectedItems.OfType<LinhaDoPlano>().Select(l => l.Posicao).Order()];

    LinhaDoPlano? Focada => Lista.SelectedItem as LinhaDoPlano;

    void AoSelecionar(object sender, SelectionChangedEventArgs e)
    {
        if (!_atualizando) AtualizarSelecao();
    }

    void AtualizarSelecao()
    {
        var selecionadas = Selecionadas();
        Subir.IsEnabled = selecionadas.Count > 0 && selecionadas[0] > 0;
        Descer.IsEnabled = selecionadas.Count > 0 && selecionadas[^1] < _linhas.Count - 1;
        MostrarDetalhe(selecionadas.Count == 1 ? Focada : null, selecionadas.Count);
    }

    void AoBotaoDeAcao(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is AcaoDoPasso acao) AplicarAcao(acao);
    }

    /// <summary>Exec e Break entram como linha nova depois da seleção; as outras ações trocam a dos commits selecionados.</summary>
    internal void AplicarAcao(AcaoDoPasso acao)
    {
        if (_editor is not { } editor) return;
        var selecionadas = Selecionadas();
        var depois = selecionadas.Count > 0 ? selecionadas[^1] + 1 : editor.Passos.Count;
        if (acao == AcaoDoPasso.Exec)
        {
            editor.InserirExec(depois, "");
            AtualizarPlano([depois]);
            Mensagem.Focus();
        }
        else if (acao == AcaoDoPasso.Break)
        {
            editor.InserirBreak(depois);
            AtualizarPlano([depois]);
        }
        else editor.DefinirAcao(selecionadas, acao);
    }

    void AoSubir(object sender, RoutedEventArgs e) => Mover(-1);

    void AoDescer(object sender, RoutedEventArgs e) => Mover(1);

    internal void Mover(int sentido)
    {
        if (_editor is null || Selecionadas() is not { Count: > 0 } selecionadas) return;
        var novas = _editor.Mover(selecionadas, sentido);
        AtualizarPlano(novas);
    }

    void AoDesfazer(object sender, RoutedEventArgs e) => _editor?.Desfazer();

    void AoRefazer(object sender, RoutedEventArgs e) => _editor?.Refazer();

    void AoAutosquash(object sender, RoutedEventArgs e)
    {
        if (Autosquash.IsChecked == true) _editor?.Autosquash();
        else _editor?.DesligarAutosquash();
    }

    void AoBackup(object sender, RoutedEventArgs e)
    {
        EnviarBackup.IsEnabled = Backup.IsChecked == true;
        if (Backup.IsChecked != true) EnviarBackup.IsChecked = false;
    }

    static string Curto(string hash) => hash.Length > 9 ? hash[..9] : hash;

    static string PrimeiraLinha(string texto) => texto.Split('\n', 2)[0].Trim();
}
