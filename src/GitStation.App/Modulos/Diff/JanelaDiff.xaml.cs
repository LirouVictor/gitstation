using GitStation.App.Localizacao;
using System.IO;
using System.Windows;
using System.Windows.Input;
using GitStation.Core.Configuracoes;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Repos;
using GitStation.Core.Saida;
using Wpf.Ui.Controls;
using GitStation.App.Modulos.JanelaPrincipal;

namespace GitStation.App.Modulos.Diff;

/// <summary>Arquivos alterados à esquerda, diff do escolhido à direita. Abre sozinha, sem depender da janela principal.</summary>
public partial class JanelaDiff : FluentWindow
{
    const double LarguraRecolhida = 54;

    readonly ServicoDiff _servico;
    string _repo;
    readonly string? _arquivoInicial;
    readonly RevisoesDoDiff? _revisoes;
    readonly DialogosDiff _dialogos;
    readonly AcoesEmArquivosLocais _acoesLocais;
    readonly bool _somenteLeitura;
    readonly bool _somenteArquivo;
    bool _descartando;
    int _carregamento;
    EscopoDoDiff _escopo;

    public JanelaDiff(ServicoDiff servico, string repo, string? arquivoInicial = null, RevisoesDoDiff? revisoes = null,
        bool somenteLeitura = false, bool somenteArquivo = false, EscopoDoDiff escopoInicial = EscopoDoDiff.Todas)
    {
        (_servico, _repo, _arquivoInicial) = (servico, repo, arquivoInicial?.Replace('\\', '/'));
        _revisoes = revisoes;
        _somenteLeitura = somenteLeitura;
        _somenteArquivo = somenteArquivo;
        _dialogos = new DialogosDiff(this);
        _acoesLocais = new(servico);
        InitializeComponent();
        Controles.CabeNaTela.Ligar(this);
        Icones.IconeDaJanela.Ligar(this);
        Title = Barra.Title = Textos.Formatar("DiffAlteracoesLocaisTitulo", Path.GetFileName(repo.TrimEnd('\\', '/')));
        Animador = new AnimadorLista(ColunaLista, LarguraRecolhida, LarguraDaLista.Padrao);
        Animador.Terminou += Lista.AoMudarEstado;
        Animador.Terminou += aberta => Divisoria.Visibility = aberta ? Visibility.Visible : Visibility.Collapsed;
        LigarMonaco(servico, repo, !somenteLeitura && revisoes is null);
        _escopo = escopoInicial;
        EscolhaDeEscopo.SelectedIndex = (int)escopoInicial;
        if (escopoInicial != EscopoDoDiff.Todas)
        {
            Monaco.ConfigurarEscopoLocal(escopoInicial);
            EscolhaDeEscopo.IsEnabled = !somenteLeitura;
        }
        Lista.PermiteDescartar = !somenteLeitura && revisoes is null && escopoInicial == EscopoDoDiff.Todas;
        if (revisoes is not null)
        {
            EscopoLocal.Visibility = Visibility.Collapsed;
            var tipo = revisoes is { Antes: not null, Stash: false } && !somenteArquivo
                ? revisoes.IncluirAntes ? Textos.Ler("DiffIntervaloInclusivo") : Textos.Ler("DiffComparacaoEstados")
                : Textos.Ler("DiffRevisoes");
            Title = Barra.Title = Textos.Formatar("DiffTituloRevisoes", tipo, Path.GetFileName(repo));
            MostrarResumoDasRevisoes(null);
            Lista.PermiteDescartar = false;
            Monaco.ConfigurarRevisoes(revisoes);
        }
        Lista.Escolheu += a => MostrarArquivoAsync(a).SemEsperar();
        Lista.PediuDescartar += a => AlterarArquivosAsync([a], a.Tipo == TipoAlteracao.Novo).SemEsperar();
        Lista.MarcacaoMudou += AtualizarAcoesMarcadas;
        AcoesMarcadas.Visibility = Lista.PermiteDescartar ? Visibility.Visible : Visibility.Collapsed;
        Lista.PediuAtualizar += () => RecarregarAsync().SemEsperar();
        Lista.PediuRecolher += Animador.Alternar;
        Loaded += async (_, _) =>
        {
            await RecarregarAsync(_arquivoInicial);
        };
    }

    public AnimadorLista Animador { get; }

    public sealed partial class Fabrica(ServicoDiff servico, PreferenciasDaJanelaServico? preferencias = null,
        ServicoDeConfiguracoes? configuracoes = null, RoteadorDeDiff? roteador = null, IGit? git = null, SaidaDeOperacoes? saida = null,
        Monaco.ServicoDoTemaDoEditor? temaDoEditor = null, IServicoDeJanelas? janelas = null)
    {
        public JanelaDiff Criar(string repo, string? arquivo = null) => Ligar(new(servico, repo, arquivo));
        public JanelaDiff CriarPrevia(string repo, string arquivo, EscopoDoDiff escopo = EscopoDoDiff.Todas) =>
            Ligar(new(servico, repo, arquivo, somenteLeitura: true, somenteArquivo: true, escopoInicial: escopo));
        public JanelaDiff CriarRevisoes(string repo, RevisoesDoDiff revisoes, string? arquivo = null) => Ligar(new(servico, repo, arquivo, revisoes));
        public JanelaDiff CriarDiffDeArquivo(string repo, RevisoesDoDiff revisoes, string arquivo) =>
            Ligar(new(servico, repo, arquivo, revisoes, somenteArquivo: true));

        JanelaDiff Ligar(JanelaDiff janela)
        {
            janela.Monaco.LigarTemaDoEditor(temaDoEditor);
            janela.Monaco.LigarPreferencias(preferencias);
            if (janelas is not null)
            {
                janela.Monaco.PediuHistoricoDeLinhas += (revisao, caminho, trecho) =>
                    janelas.Abrir(JanelaHistoricoDoArquivo.IdDasLinhas, new PedidoDeArquivoGit(janela.ProjetoAtual(), revisao, caminho, Trecho: trecho));
            }
            janela.LigarLarguraDaLista(preferencias);
            return janela;
        }
    }

    public ListaArquivos ListaDeArquivos => Lista;

    Projeto ProjetoAtual() => AbasDosProjetos.SelectedItem as Projeto ?? new(Path.GetFileName(_repo.TrimEnd('\\', '/')), _repo);

    PreferenciasDaJanelaServico? _preferencias;

    /// <summary>Largura da lista lembrada entre aberturas (a divisória grava ao soltar).</summary>
    internal void LigarLarguraDaLista(PreferenciasDaJanelaServico? preferencias)
    {
        _preferencias = preferencias;
        if (preferencias is not null) Animador.LarguraAberta = LarguraDaLista.Ajustar(preferencias.Valor.LarguraDaListaDiff);
    }

    void AoArrastarDivisoria(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        if (!Animador.Expandida) return;
        Animador.LarguraAberta = LarguraDaLista.AposArrastar(ColunaLista.ActualWidth, e.HorizontalChange, ActualWidth);
    }

    void AoSoltarDivisoria(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        var largura = Animador.LarguraAberta;
        _preferencias?.Alterar(p => p with { LarguraDaListaDiff = largura });
    }

    /// <summary>Lê o git status de novo e mantém o arquivo escolhido, se ele ainda estiver alterado.</summary>
    public async Task RecarregarAsync(string? escolher = null)
    {
        var carga = ++_carregamento;
        InvalidarPrevia();
        var lista = _revisoes is null
            ? await _servico.ListarLocaisAsync(_repo, _escopo, incluirAssinaturas: !_somenteLeitura)
            : await _servico.ListarRevisoesAsync(_repo, _revisoes);
        if (carga != _carregamento) return;
        if (!await ResolverEdicaoAsync()) return;
        if (carga != _carregamento) return;
        if (!lista.EhOk)
        {
            Lista.Definir([]);
            MostrarMensagem(Textos.Formatar("DiffErroListar", lista.Erro));
            return;
        }
        var arquivos = _somenteArquivo ? SelecionarArquivoDaRevisao(lista.Valor, _arquivoInicial) : lista.Valor;
        MostrarResumoDasRevisoes(arquivos.Count);
        Lista.Definir(arquivos, escolher);
        if (arquivos.Count == 0) MostrarMensagem(_somenteArquivo && _revisoes is not null
            ? Textos.Ler("DiffNenhumaDiferenca")
            : Textos.Ler("DiffNenhumArquivo"));
    }

    internal static IReadOnlyList<ArquivoAlterado> SelecionarArquivoDaRevisao(IReadOnlyList<ArquivoAlterado> arquivos, string? caminho)
    {
        var alvo = arquivos.FirstOrDefault(a => a.Caminho == caminho)
            ?? arquivos.FirstOrDefault(a => a.Antigo is not null && a.Antigo == caminho);
        return alvo is null ? [] : [alvo];
    }

    void MostrarResumoDasRevisoes(int? arquivos)
    {
        var resumo = _somenteArquivo || _revisoes is null ? null : ResumoDaComparacao(_revisoes, arquivos);
        ResumoDasRevisoes.Text = resumo ?? "";
        ResumoDasRevisoes.Visibility = resumo is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Faixa acima da lista quando a janela compara dois commits (nulo nos outros diffs de revisão).</summary>
    internal static string? ResumoDaComparacao(RevisoesDoDiff revisoes, int? arquivos)
    {
        if (revisoes is not { Antes: { } antes, Stash: false }) return null;
        var de = antes[..Math.Min(9, antes.Length)];
        var para = revisoes.Depois[..Math.Min(9, revisoes.Depois.Length)];
        var quantos = arquivos switch
        {
            null => Textos.Ler("DiffLendoDiferencas"),
            0 => Textos.Ler("DiffNenhumDiferente"),
            1 => Textos.Ler("DiffUmDiferente"),
            _ => Textos.Formatar("DiffArquivosDiferentes", arquivos),
        };
        var origem = Textos.Formatar(revisoes.IncluirAntes ? "DiffSaldoMudancas" : "DiffEstados", de, para);
        return $"{origem} {quantos}";
    }

    async void AoTrocarEscopo(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _revisoes is not null) return;
        var novo = (EscopoDoDiff)EscolhaDeEscopo.SelectedIndex;
        if (novo == _escopo) return;
        if (!await ResolverEdicaoAsync())
        {
            EscolhaDeEscopo.SelectedIndex = (int)_escopo;
            return;
        }
        _escopo = novo;
        Lista.PermiteDescartar = !_somenteLeitura && _escopo == EscopoDoDiff.Todas;
        AjudaDoEscopo.Visibility = !_somenteLeitura && !Lista.PermiteDescartar ? Visibility.Visible : Visibility.Collapsed;
        AcoesMarcadas.Visibility = Lista.PermiteDescartar ? Visibility.Visible : Visibility.Collapsed;
        Monaco.ConfigurarEscopoLocal(_escopo);
        MostrarMensagem(Textos.Ler("DiffCarregandoAlteracoes"));
        await RecarregarAsync();
    }

    void AtualizarAcoesMarcadas()
    {
        var marcados = Lista.Marcados;
        MarcarNovos.IsEnabled = !_descartando && Lista.TemArquivosNovos;
        MarcarTodos.IsEnabled = !_descartando && Lista.Total > 0;
        MarcarTodos.Texto = Lista.TodosMarcados ? Textos.Ler("DiffDesmarcarTodos") : Textos.Ler("DiffMarcarTodos");
        ExcluirMarcados.IsEnabled = !_descartando && marcados.Any(a => AcoesEmArquivosLocais.PodeAlterar(a, true));
        DescartarMarcados.IsEnabled = !_descartando && marcados.Any(a => AcoesEmArquivosLocais.PodeAlterar(a, false));
        if (!_descartando) TotalMarcados.Text = marcados.Count == 1 ? Textos.Ler("DiffUmMarcado") : Textos.Formatar("DiffArquivosMarcados", marcados.Count);
    }

    void AoMarcarNovos(object sender, RoutedEventArgs e) => Lista.MarcarArquivosNovos();

    void AoMarcarTodos(object sender, RoutedEventArgs e) => Lista.AlternarTodos();

    async void AoExcluirMarcados(object sender, RoutedEventArgs e) => await AlterarArquivosAsync(Lista.Marcados, excluir: true);

    async void AoDescartarMarcados(object sender, RoutedEventArgs e) => await AlterarArquivosAsync(Lista.Marcados, excluir: false);

    internal async Task AlterarArquivosAsync(IReadOnlyList<ArquivoAlterado> arquivos, bool excluir, IServicoDeDialogos? dialogos = null)
    {
        if (!Lista.PermiteDescartar || _descartando) return;
        _descartando = true;
        AtualizarAcoesMarcadas();
        try
        {
            if (!await ResolverEdicaoAsync()) return;
            TotalMarcados.Text = excluir ? Textos.Ler("DiffExcluindoNovos") : Textos.Ler("DiffDescartandoAlteracoes");
            Monaco.IsEnabled = false;
            EscolhaDeEscopo.IsEnabled = false;
            if (await _acoesLocais.ExecutarAsync([.. arquivos.Select(a => new AlvoDeArquivoLocal(_repo, a))], excluir, dialogos ?? _dialogos))
            {
                MostrarMensagem(Textos.Ler("DiffCarregandoAlteracoes"));
                await RecarregarAsync();
            }
        }
        finally
        {
            _descartando = false;
            Monaco.IsEnabled = true;
            EscolhaDeEscopo.IsEnabled = true;
            AtualizarAcoesMarcadas();
        }
    }

    void AoTecla(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.PageDown or Key.PageUp)
        {
            Lista.NavegarArquivo(e.Key == Key.PageDown ? 1 : -1);
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            RecarregarAsync().SemEsperar();
            e.Handled = true;
        }
        else if (e.Key == Key.B && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Animador.Alternar();
            e.Handled = true;
        }
        else if (Monaco.IsVisible && e.Key == Key.F7)
        {
            Monaco.Navegar(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            e.Handled = true;
        }
    }
}
