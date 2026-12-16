using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Worktrees;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Worktrees;

public sealed record PedidoDaNovaWorktreeEmLote(IReadOnlyList<Projeto> Repositorios);

public sealed record RespostaDaNovaWorktreeEmLote(OpcoesDeWorktreeEmLote Opcoes, bool AbrirNoEditor);

public sealed record LinhaDoPlanoEmLote(string Projeto, string Base, string Pasta, string Texto, SymbolRegular Icone, Brush? Cor, bool Erro, bool Aviso);

/// <summary>
/// Nova worktree nos projetos marcados: a mesma branch e uma pasta-mãe, com a prévia de cada projeto (pronto, aviso de base
/// trocada ou de branch existente, erro). A execução refaz cada plano.
/// </summary>
public partial class JanelaNovaWorktreeEmLote : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "git.worktrees-lote";
    readonly NovaWorktreeEmLote _lote;
    readonly SugestoesDeBranches _sugestoes;
    readonly CriacaoDeWorktree _criacao;
    readonly PreferenciasDeWorktrees _preferencias;
    readonly DispatcherTimer _espera = new() { Interval = TimeSpan.FromMilliseconds(300) };
    readonly Dictionary<string, IReadOnlyList<string>> _copiar = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<Projeto> _repositorios = [];
    bool _pastaManual;
    bool _sugerindo;
    int _validacao;

    public JanelaNovaWorktreeEmLote(ContextoDeJanela contexto, NovaWorktreeEmLote lote, SugestoesDeBranches sugestoes, CriacaoDeWorktree criacao,
        PreferenciasDeWorktrees preferencias, EditorDeCodigo editor) : base(contexto)
    {
        (_lote, _sugestoes, _criacao, _preferencias) = (lote, sugestoes, criacao, preferencias);
        InitializeComponent();
        _espera.Tick += (_, _) =>
        {
            _espera.Stop();
            PlanejarAsync().SemEsperar();
        };
        DependencyPropertyDescriptor.FromProperty(CampoComSugestoes.TextProperty, typeof(CampoComSugestoes)).AddValueChanged(Base, (_, _) => Agendar());
        AbrirNoEditor.IsEnabled = editor.Existe;
        ContentRendered += (_, _) => Branch.Focus();
        Closed += (_, _) => _espera.Stop();
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDaNovaWorktreeEmLote pedido) return;
        _repositorios = pedido.Repositorios;
        Title = Textos.Formatar("WorktreeLoteTitulo", Plural.De(_repositorios.Count, "WorktreeProjetosMarcados"));
        CarregarAsync().SemEsperar();
    }

    async Task CarregarAsync()
    {
        Base.ItemsSource = await _sugestoes.BasesAsync(_repositorios);
        foreach (var projeto in _repositorios)
        {
            var lembrados = _preferencias.Copiar(projeto.Caminho);
            _copiar[projeto.Caminho] = lembrados ?? [.. (await _criacao.IgnoradosAsync(projeto.Caminho)).Where(PreferenciasDeWorktrees.SugerirPorPadrao)];
        }
        Agendar();
    }

    void AoMudar(object sender, TextChangedEventArgs e) => Agendar();

    void AoEditarPasta(object sender, TextChangedEventArgs e)
    {
        if (!_sugerindo) _pastaManual = PastaMae.Text.Trim().Length > 0;
        Agendar();
    }

    void AoEscolherPasta(object sender, RoutedEventArgs e)
    {
        var dialogo = new OpenFolderDialog { Title = Textos.Ler("WorktreeEscolherPastaMae") };
        if (dialogo.ShowDialog(this) == true) PastaMae.Text = Path.Combine(dialogo.FolderName, CriacaoDeWorktree.NomeDaPasta(NomeDaBranch()));
    }

    string NomeDaBranch() => Branch.Text.Trim().Length > 0 ? Branch.Text.Trim() : "worktree";

    void Agendar()
    {
        if (_repositorios.Count == 0) return;
        if (!_pastaManual)
        {
            _sugerindo = true;
            var pai = Path.GetDirectoryName(_repositorios[0].Caminho.TrimEnd('\\', '/')) ?? _repositorios[0].Caminho;
            PastaMae.Text = Branch.Text.Trim().Length == 0 ? "" : Path.Combine(pai, "worktrees", CriacaoDeWorktree.NomeDaPasta(Branch.Text));
            _sugerindo = false;
        }
        Criar.IsEnabled = false;
        _espera.Stop();
        _espera.Start();
    }

    OpcoesDeWorktreeEmLote Opcoes() => new(Branch.Text.Trim(), Base.Text.Trim(), PastaMae.Text.Trim())
    {
        Copiar = CopiarIgnorados.IsChecked == true ? new Dictionary<string, IReadOnlyList<string>>(_copiar, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, IReadOnlyList<string>>(),
    };

    async Task PlanejarAsync()
    {
        var numero = ++_validacao;
        var opcoes = Opcoes();
        Criar.Content = Textos.Formatar("WorktreeLoteCriar", Plural.De(_repositorios.Count, "Worktrees"));
        if (opcoes.Branch.Length == 0 || !Path.IsPathFullyQualified(opcoes.PastaMae))
        {
            Planos.ItemsSource = _repositorios.Select(p => new LinhaDoPlanoEmLote(p.Nome, "", "", "", SymbolRegular.Empty, null, false, false)).ToList();
            Resumo.Text = Textos.Ler(opcoes.Branch.Length == 0 ? "WorktreeLoteInformeBranch" : "WorktreeCaminhoAbsolutoCurto");
            return;
        }
        var linhas = new List<LinhaDoPlanoEmLote>();
        foreach (var projeto in _repositorios)
        {
            var plano = await _lote.PlanejarAsync(projeto, opcoes);
            if (numero != _validacao) return;
            linhas.Add(Linha(plano));
        }
        Planos.ItemsSource = linhas;
        var erros = linhas.Count(l => l.Erro);
        var avisos = linhas.Count(l => l.Aviso);
        Resumo.Text = Textos.Formatar("WorktreeLoteResumo", Plural.De(linhas.Count, "Worktrees"), Plural.De(avisos, "WorktreeAvisos"), Plural.De(erros, "WorktreeErros"));
        // Com erro em algum, cria nos outros (como os outros lotes): o resumo mostra quem ficou de fora.
        Criar.IsEnabled = erros < linhas.Count;
    }

    LinhaDoPlanoEmLote Linha(PlanoNoProjeto p)
    {
        if (!p.Plano.EhOk)
            return new(p.Projeto.Nome, p.BaseUsada, p.Pasta, p.Plano.Erro.Causa, SymbolRegular.ErrorCircle16, Cor("Tema.Vermelho"), true, false);
        if (p.Aviso.Length > 0)
            return new(p.Projeto.Nome, p.BaseUsada, p.Pasta, p.Aviso, SymbolRegular.Warning16, Cor("Tema.Amarelo"), false, true);
        return new(p.Projeto.Nome, p.BaseUsada, p.Pasta, Textos.Ler("WorktreeLotePronto"), SymbolRegular.CheckmarkCircle16, Cor("Tema.Verde"), false, false);
    }

    Brush? Cor(string chave) => TryFindResource(chave) as Brush;

    void AoCriar(object sender, RoutedEventArgs e)
    {
        Resultado = new RespostaDaNovaWorktreeEmLote(Opcoes(), AbrirNoEditor.IsChecked == true);
        Close();
    }
}
