using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Patch;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.Patch;

/// <summary>
/// Aplicar patch: o patch vem da área de transferência, de um arquivo aberto ou arrastado; a prévia lista os arquivos com
/// +/− e se encaixam, e o diff de cada um. A janela só decide: devolve <see cref="OpcoesDeAplicarPatch"/> e a operação roda
/// pelo coordenador (Atividade e decisão de conflito como nas outras).
/// </summary>
public partial class JanelaAplicarPatch : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "git.dialogo-aplicar-patch";

    /// <summary>Id do comando no catálogo (menu Git avançado e paleta Ctrl+K).</summary>
    public const string IdDoComando = "git.aplicar-patch";

    // Um patch maior que isso não é texto colado: protege a janela de abrir um arquivo errado de centenas de MB.
    const long TamanhoMaximo = 32L * 1024 * 1024;

    readonly LeitorDePatch _leitor;
    readonly ServicoDiff _servicoDiff;
    readonly LeituraDePrevia _analise = new();
    readonly LeituraDePrevia _leituraDoDiff = new();
    Projeto? _projeto;
    byte[]? _patch;
    PreviaDoPatch? _previa;
    CommitDoPatch? _commit;

    public JanelaAplicarPatch(ContextoDeJanela contexto, LeitorDePatch leitor, ServicoDiff servicoDiff,
        PreferenciasDaJanelaServico? preferencias = null, ServicoDoTemaDoEditor? temaDoEditor = null) : base(contexto)
    {
        (_leitor, _servicoDiff) = (leitor, servicoDiff);
        InitializeComponent();
        Monaco.LigarTemaDoEditor(temaDoEditor);
        Monaco.LigarPreferencias(preferencias);
        Monaco.SemCopiarPatch();
        Closed += (_, _) =>
        {
            _analise.Cancelar();
            _leituraDoDiff.Cancelar();
        };
        MostrarSemPatch();
    }

    public object? Resultado { get; private set; }

    internal PreviaDoPatch? Previa => _previa;

    public void Receber(object? parametro)
    {
        if (parametro is not Projeto projeto) return;
        _projeto = projeto;
        Title = Textos.Formatar("PatchTitulo", projeto.Nome);
        Monaco.Configurar(_servicoDiff, projeto.Caminho);
        Monaco.ConfigurarEscopoLocal(EscopoDoDiff.Todas);
        // Patch já copiado (do GitStation, de um e-mail, de um PR): vem colado, sem precisar de mais um clique.
        if (LerAreaDeTransferencia() is { } texto && TextoDoPatch.PareceUmPatch(texto)) Carregar(TextoDoPatch.DoTextoCopiado(texto), Textos.Ler("PatchDaAreaDeTransferencia"));
    }

    /// <summary>Para os testes e a galeria: o patch como se tivesse vindo de um arquivo.</summary>
    internal void Carregar(byte[] patch, string origem)
    {
        _patch = patch;
        _commit = TextoDoPatch.LerCommit(patch);
        Origem.Text = origem;
        PainelDoCommit.Visibility = _commit is null ? Visibility.Collapsed : Visibility.Visible;
        ComoCommit.IsChecked = false;
        AutorDoCommit.Text = _commit is null ? "" : Textos.Formatar(_commit.Quantidade > 1 ? "PatchAutorVarios" : "PatchAutor", _commit.Autor, _commit.Assunto, _commit.Quantidade);
        AtualizarDestinos();
        AnalisarAsync().SemEsperar();
    }

    static string? LerAreaDeTransferencia()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (System.Runtime.InteropServices.ExternalException) { return null; }
    }

    void AoColar(object sender, RoutedEventArgs e) => Colar();

    void Colar()
    {
        var texto = LerAreaDeTransferencia();
        if (!TextoDoPatch.PareceUmPatch(texto))
        {
            MostrarSituacao(Textos.Ler("PatchAreaSemPatch"), TomDeCor.Amarelo);
            return;
        }
        Carregar(TextoDoPatch.DoTextoCopiado(texto!), Textos.Ler("PatchDaAreaDeTransferencia"));
    }

    // Ctrl+V fora de um campo de texto cola o patch (dentro do editor, o Monaco fica com a tecla).
    void AoTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control || e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase) return;
        Colar();
        e.Handled = true;
    }

    void AoAbrir(object sender, RoutedEventArgs e)
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog { Filter = Textos.Ler("PatchFiltroDoArquivo"), CheckFileExists = true };
        if (dialogo.ShowDialog(this) == true) CarregarArquivo(dialogo.FileName);
    }

    void AoArrastar(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void AoSoltar(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } arquivos) CarregarArquivo(arquivos[0]);
        e.Handled = true;
    }

    void CarregarArquivo(string caminho)
    {
        try
        {
            if (new FileInfo(caminho).Length > TamanhoMaximo)
            {
                MostrarSituacao(Textos.Ler("PatchArquivoGrande"), TomDeCor.Vermelho);
                return;
            }
            Carregar(File.ReadAllBytes(caminho), Path.GetFileName(caminho));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MostrarSituacao(Textos.Formatar("PatchNaoLeuArquivo", ex.Message), TomDeCor.Vermelho);
        }
    }

    DestinoDoPatch Destino => DestinoStaging.IsChecked == true ? DestinoDoPatch.SoStaging
        : DestinoPastaEStaging.IsChecked == true ? DestinoDoPatch.PastaEStaging : DestinoDoPatch.PastaDeTrabalho;

    void AoDestino(object sender, RoutedEventArgs e)
    {
        foreach (var segmento in new ToggleButton[] { DestinoPasta, DestinoPastaEStaging, DestinoStaging }) segmento.IsChecked = segmento == sender;
        AnalisarAsync().SemEsperar();
    }

    // O git am aplica na pasta e no staging e faz o commit: o destino não vale e fica apagado.
    void AoComoCommit(object sender, RoutedEventArgs e)
    {
        AtualizarDestinos();
        AnalisarAsync().SemEsperar();
    }

    void AtualizarDestinos()
    {
        var am = ComoCommit.IsChecked == true;
        Destinos.IsEnabled = !am;
        Destinos.Opacity = am ? 0.55 : 1;
        Destinos.ToolTip = am ? Textos.Ler("PatchDestinoDoAm") : null;
        ToolTipService.SetShowOnDisabled(Destinos, true);
        Aplicar.Content = Textos.Ler(am ? "PatchCriarCommits" : "PatchAplicar");
    }

    void AoAplicar(object sender, RoutedEventArgs e)
    {
        if (_projeto is null || _patch is null || _previa is not { PodeAplicar: true } previa) return;
        Resultado = new OpcoesDeAplicarPatch(_projeto, _patch, previa);
        Close();
    }
}
