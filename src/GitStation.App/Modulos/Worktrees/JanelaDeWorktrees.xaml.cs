using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Localizacao;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.Core.Worktrees;

namespace GitStation.App.Modulos.Worktrees;

public sealed record LinhaDeArquivoDaWorktree(string Situacao, string Caminho, ContagemDeLinhas? Linhas, TomDeCor Tom)
{
    public static LinhaDeArquivoDaWorktree De(ArquivoDaWorktree a) => new(a.Situacao, a.Caminho,
        a.Adicionadas is { } mais && a.Removidas is { } menos ? new(mais, menos) : null, a.Situacao switch
        {
            "A" => TomDeCor.Verde, "D" => TomDeCor.Vermelho, "?" => TomDeCor.Neutro, "U" => TomDeCor.Vermelho, "R" => TomDeCor.Azul, _ => TomDeCor.Amarelo,
        });
}

/// <summary>
/// Janela Worktrees de um repositório: a lista das pastas à esquerda (principal, alteradas, bloqueadas, pela metade, sem pasta) e o
/// detalhe da escolhida à direita, com as ações que valem para ela.
/// </summary>
public partial class JanelaDeWorktrees : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.worktrees";
    readonly LeitorDeWorktrees _leitor;
    readonly AcoesDeWorktrees _acoes;
    readonly AcoesDoProjeto _doProjeto;
    readonly AcoesGit _protecao;
    readonly IServicoDeJanelas _janelas;
    Projeto? _projeto;
    Projeto? _projetoPendente;
    readonly bool _temEditor;
    bool _ocupada;
    int _leitura;

    public JanelaDeWorktrees(ContextoDeJanela contexto, LeitorDeWorktrees leitor, AcoesDeWorktrees acoes, AcoesDoProjeto doProjeto,
        AcoesGit protecao, IServicoDeJanelas janelas) : base(contexto)
    {
        (_leitor, _acoes, _doProjeto, _protecao, _janelas) = (leitor, acoes, doProjeto, protecao, janelas);
        InitializeComponent();
        _temEditor = acoes.Editor.Existe;
    }

    LinhaDeWorktree? Selecionada => Pastas.SelectedItem as LinhaDeWorktree;

    public void Receber(object? parametro)
    {
        if (parametro is not Projeto projeto) return;
        projeto = _acoes.PrincipalDe(projeto);
        if (_ocupada)
        {
            if (_projeto?.Caminho != projeto.Caminho) _projetoPendente = projeto;
            return;
        }
        if (_projeto?.Caminho != projeto.Caminho) Pastas.ItemsSource = null;
        _projeto = projeto;
        Title = Textos.Formatar("WorktreesTitulo", projeto.Nome);
        AtualizarAsync().SemEsperar();
    }

    protected override bool PodeFechar() => !_ocupada;

    void AoSelecionar(object sender, RoutedEventArgs e)
    {
        AtualizarAcoes();
        MostrarDetalheAsync().SemEsperar();
    }

    void AtualizarAcoes()
    {
        var s = Selecionada;
        var livre = !_ocupada && s is not null;
        var comPasta = livre && s!.PastaExiste;
        Abrir.IsEnabled = Editor.IsEnabled = Terminal.IsEnabled = Diff.IsEnabled = Commit.IsEnabled = Historico.IsEnabled = comPasta;
        Bloquear.Texto = Textos.Ler(s?.Bloqueada == true ? "WorktreeDesbloquear" : "WorktreeBloquearReticencias");
        Bloquear.IsEnabled = livre && s is { Principal: false };
        Remover.IsEnabled = comPasta && s is { Principal: false, Bloqueada: false };
        Remover.ToolTip = s is { Bloqueada: true } ? Mensagens.Ler("WorktreeBloqueadaNaoRemove") : null;
        var semPasta = s is { PastaExiste: false, Principal: false };
        foreach (var acao in new FrameworkElement[] { Abrir, Editor, Terminal, Diff, Commit, Historico, Remover })
            acao.Visibility = semPasta || (acao == Editor && !_temEditor) ? Visibility.Collapsed : Visibility.Visible;
        Bloquear.Visibility = s is { Principal: false } && !semPasta ? Visibility.Visible : Visibility.Collapsed;
        LimparEste.Visibility = semPasta ? Visibility.Visible : Visibility.Collapsed;
        LimparEste.IsEnabled = Limpar.IsEnabled = !_ocupada && !(s?.Bloqueada ?? false);
        Adicionar.IsEnabled = Atualizar.IsEnabled = !_ocupada;
    }

    async Task MostrarDetalheAsync()
    {
        var s = Selecionada;
        var leitura = ++_leitura;
        NomeDaPasta.Text = s?.Nome ?? Textos.Ler("WorktreesSelecione");
        EtiquetasDaPasta.ItemsSource = s?.Etiquetas;
        Caminho.Text = s?.Pasta ?? "";
        Caminho.ToolTip = s?.Pasta;
        BranchDaPasta.Text = s?.Branch ?? "";
        Rastreamento.Text = Rastreio(s);
        CriadaAPartirDe.Text = UltimoCommit.Text = "…";
        Aviso.Visibility = s is { Aviso.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        TextoDoAviso.Text = s?.Aviso ?? "";
        Arquivos.ItemsSource = null;
        ResumoDosArquivos.Text = "";
        SemArquivos.Visibility = Visibility.Collapsed;
        if (s is null) return;

        var detalhe = await _leitor.DetalharAsync(s.Worktree);
        if (leitura != _leitura) return;
        CriadaAPartirDe.Text = detalhe.CriadaAPartirDe.Length > 0 ? detalhe.CriadaAPartirDe : "—";
        UltimoCommit.Text = detalhe.UltimoCommit is { } c
            ? $"{c.Assunto} · {c.Autor} · {DataRelativa.Texto(c.Data, DateTimeOffset.Now)}" : "—";
        UltimoCommit.ToolTip = detalhe.UltimoCommit?.Hash;
        var arquivos = detalhe.Arquivos.Select(LinhaDeArquivoDaWorktree.De).ToList();
        Arquivos.ItemsSource = arquivos;
        ResumoDosArquivos.Text = arquivos.Count == 0 ? "" : Plural.De(arquivos.Count, "WorktreeArquivos");
        SemArquivos.Text = Textos.Ler(s.PastaExiste ? "WorktreeNadaAlterado" : "WorktreePastaNaoExisteMais");
        SemArquivos.Visibility = arquivos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static string Rastreio(LinhaDeWorktree? s)
    {
        if (s?.Estado is not { } e) return s is null ? "" : "—";
        if (!e.TemUpstream) return Textos.Ler("WorktreeSemUpstream");
        if (e.Ahead == 0 && e.Behind == 0) return Textos.Formatar("WorktreeRastreioEmDia", e.Upstream);
        List<string> partes = [e.Upstream];
        if (e.Ahead > 0) partes.Add(Plural.De(e.Ahead, "WorktreeParaEnviar"));
        if (e.Behind > 0) partes.Add(Plural.De(e.Behind, "WorktreeParaBaixar"));
        return string.Join(" · ", partes);
    }

    async void AoAtualizar(object sender, RoutedEventArgs e) => await AtualizarAsync();

    Projeto? ProjetoSelecionado => _projeto is { } p && Selecionada is { } s ? _acoes.ProjetoDaPasta(p, s.Worktree) : null;

    void AoAbrir(object sender, RoutedEventArgs e)
    {
        if (Selecionada is { } s) AcoesDeWorktrees.AbrirPasta(s.Pasta);
    }

    void AoEditor(object sender, RoutedEventArgs e)
    {
        if (Selecionada is { } s) _acoes.AbrirNoEditorAsync(s.Pasta).SemEsperar();
    }

    void AoTerminal(object sender, RoutedEventArgs e)
    {
        if (ProjetoSelecionado is { } p) _doProjeto.AbrirTerminalAsync(p).SemEsperar();
    }

    void AoDiff(object sender, RoutedEventArgs e)
    {
        if (ProjetoSelecionado is { } p) _doProjeto.VerDiffAsync(p).SemEsperar();
    }

    async void AoCommit(object sender, RoutedEventArgs e)
    {
        if (ProjetoSelecionado is { } p) await AtualizarAsync(() => _doProjeto.RodarSoNesteAsync(p, "git.commit"));
    }

    void AoHistorico(object sender, RoutedEventArgs e)
    {
        if (ProjetoSelecionado is { } p) _doProjeto.AbrirHistorico(p);
    }

    async void AoAdicionar(object sender, RoutedEventArgs e)
    {
        if (_projeto is { } p) await AtualizarAsync(() => _acoes.NovaAsync(new PedidoDaNovaWorktree(p)), selecionarCriada: true);
    }

    async void AoBloquear(object sender, RoutedEventArgs e)
    {
        if (Selecionada is not { Principal: false } s) return;
        if (s.Bloqueada)
        {
            await BloquearAsync("");
            return;
        }
        var pedido = new PedidoDeFormulario(Textos.Ler("WorktreeBloquearTitulo"), Textos.Formatar("WorktreeBloquearDescricao", s.Nome),
            [new CampoTexto("motivo", Textos.Ler("WorktreeMotivoOpcional"))], Textos.Ler("WorktreeBloquear"), Largura: 480, Altura: 300);
        if (await _janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is RespostaDeFormulario resposta)
            await BloquearAsync(resposta.Texto("motivo").Trim());
    }

    /// <summary>Bloqueia (com o motivo) ou desbloqueia a selecionada; o teste chama direto, sem o formulário do motivo.</summary>
    internal Task BloquearAsync(string motivo)
    {
        if (_projeto is not { } p || Selecionada is not { Principal: false } s) return Task.CompletedTask;
        return AtualizarAsync(() => _acoes.BloquearAsync(p, s.Worktree, !s.Bloqueada, motivo));
    }

    async void AoRemover(object sender, RoutedEventArgs e)
    {
        if (_projeto is { } p && Selecionada is { Principal: false, Bloqueada: false } s)
            await AtualizarAsync(() => _acoes.RemoverAsync(p, s.Pasta));
    }

    async void AoLimpar(object sender, RoutedEventArgs e)
    {
        if (_projeto is { } p) await AtualizarAsync(() => _acoes.LimparRegistrosAsync(p));
    }

    async Task AtualizarAsync(Func<Task>? acao = null, bool selecionarCriada = false)
    {
        if (_ocupada || _projeto is not { } projeto) return;
        var caminho = Selecionada?.Pasta;
        var antes = (Pastas.ItemsSource as IEnumerable<LinhaDeWorktree>)?.Select(l => l.Pasta).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        _ocupada = true;
        AtualizarAcoes();
        try
        {
            await _protecao.Proteger(async () =>
            {
                if (acao is not null) await acao();
                var lista = await _leitor.ListarAsync(projeto.Caminho);
                if (!lista.EhOk)
                {
                    Contagem.Text = lista.Erro.ToString();
                    return;
                }
                var estados = await _leitor.EstadosAsync(lista.Valor);
                var linhas = lista.Valor.Select((w, i) => new LinhaDeWorktree(w, estados[i])).ToList();
                Pastas.ItemsSource = linhas;
                var nova = selecionarCriada ? linhas.FirstOrDefault(l => !antes.Contains(l.Pasta)) : null;
                Pastas.SelectedItem = nova ?? linhas.FirstOrDefault(l => l.Pasta == caminho) ?? linhas.FirstOrDefault();
                var semPasta = linhas.Count(l => !l.PastaExiste && !l.Principal);
                Contagem.Text = semPasta == 0 ? Plural.De(linhas.Count, "WorktreeRegistradas")
                    : $"{Plural.De(linhas.Count, "WorktreeRegistradas")} · {Plural.De(semPasta, "WorktreeSemPasta")}";
                Limpar.Texto = Textos.Formatar("WorktreeLimparRegistrosContagem", semPasta);
                Limpar.Visibility = semPasta > 0 ? Visibility.Visible : Visibility.Collapsed;
            });
        }
        finally
        {
            _ocupada = false;
            AtualizarAcoes();
            if (_projetoPendente is { } pendente)
            {
                _projetoPendente = null;
                Receber(pendente);
            }
        }
    }
}
