using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Personalizacao;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Janela principal: só liga controles ao ViewModel (pílulas do catálogo, atalhos, animação da barra, divisória da Saída).
/// Nenhuma regra de negócio mora aqui.
/// </summary>
public partial class JanelaPrincipal : JanelaBase
{
    const double LarguraDoTrilho = 56;
    const double LarguraDaBarra = 248;

    readonly JanelaPrincipalViewModel _modelo;
    readonly PedidosDaJanela _pedidos;
    readonly IServicoDeJanelas _janelas;
    readonly GitStation.Core.CherryPick.ServicoDaFila _fila;
    readonly AcoesDoProjeto _doProjeto;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly GitStation.Core.Configuracoes.ServicoDeConfiguracoes _configuracoes;
    string? _versaoDisponivel;

    /// <summary>Divide as colunas em estrela da grade sem transbordar (o DataGrid sozinho passava da área).</summary>
    internal ColunasEmEstrela ColunasDaGrade { get; }
    bool _atualizandoInterruptorDaRegra;
    readonly AcoesGit _acoes;
    readonly OperacoesLote.AcoesDeManutencao _manutencao;

    public JanelaPrincipal(
        ContextoDeJanela contexto, JanelaPrincipalViewModel modelo, AcoesGit acoes, PedidosDaJanela pedidos,
        DialogosComResumoNaSaida dialogos, IServicoDeJanelas janelas, GitStation.Core.CherryPick.ServicoDaFila fila,
        AcoesDoProjeto doProjeto, PreferenciasDaJanelaServico preferencias, GitStation.Core.Configuracoes.ServicoDeConfiguracoes configuracoes,
        IPreferenciasDeAparencia aparencia, AtividadeDaSessao atividade, AcoesDeEdicaoGit edicaoGit,
        OperacoesLote.AcoesDeManutencao manutencao) : base(contexto)
    {
        (_modelo, _pedidos, _janelas, _fila, _doProjeto, _preferencias) = (modelo, pedidos, janelas, fila, doProjeto, preferencias);
        (_acoes, _manutencao) = (acoes, manutencao);
        _configuracoes = configuracoes;
        InitializeComponent();
        Cabecalho.Configurar(ResumoDosProjetos, BarraDePilulas);
        Grade.LayoutDasColunas = new(Grade, preferencias, GradeComLayout.Projetos, fixas: 1);
        ColunasDaGrade = new ColunasEmEstrela(Grade);
        AncoraDaPaleta = BuscaUnica;
        AtualizarRegraDeCheckout();
        InterruptorDaRegra.Checked += AoMudarInterruptorDaRegra;
        InterruptorDaRegra.Unchecked += AoMudarInterruptorDaRegra;
        _configuracoes.Alterado += AoMudarConfiguracoes;
        Closed += (_, _) => _configuracoes.Alterado -= AoMudarConfiguracoes;
        DataContext = modelo;
        AtualizarColunas();
        modelo.Grade.PropertyChanged += AoMudarGrade;
        Closed += (_, _) => modelo.Grade.PropertyChanged -= AoMudarGrade;
        doProjeto.Worktrees.IrParaPasta += IrParaPasta;
        Closed += (_, _) => doProjeto.Worktrees.IrParaPasta -= IrParaPasta;
        acoes.BranchAbertaEmWorktree += AoBranchAbertaEmWorktree;
        Closed += (_, _) => acoes.BranchAbertaEmWorktree -= AoBranchAbertaEmWorktree;
        Animador = new AnimadorBarraLateral(Hospedeiro, BarraLateralVisual, Centro, ColunaLateral, LarguraDoTrilho, LarguraDaBarra);
        if (modelo.BarraLateral.Recolhida) Animador.DefinirSemAnimar(false);

        MontarPilulas();
        Ligar(acoes, dialogos);
        LigarDicasDeAtalho(contexto.Atalhos);

        LigarPainelDeAtividade(atividade, edicaoGit, dialogos);
        LigarLayoutOpcional(aparencia);
        Loaded += AoCarregar;
        Activated += (_, _) => _modelo.Grade.AtualizarAoFocarAsync().SemEsperar();
    }

    public AnimadorBarraLateral Animador { get; }

    public BarraDePilulas BarraDeAcoes => BarraDePilulas;

    protected override SnackbarPresenter ApresentadorDeAvisos => AvisosDosProjetos;

    public double ColunaDaBarra => ColunaLateral.ActualWidth;

    public GradePadrao GradeDeProjetos => Grade;

    void AoMudarGrade(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GradeDeProjetosViewModel.TemFonteDeVersao)) AtualizarColunas();
        if (e.PropertyName is nameof(GradeDeProjetosViewModel.QuantidadeMarcada) or nameof(GradeDeProjetosViewModel.Total)
            or nameof(GradeDeProjetosViewModel.TextoForaDaBusca)) Cabecalho.InvalidateMeasure();
    }

    public void AlternarBarra()
    {
        if (Animador.Animando) return;
        if (BarraLateralVisual.IsKeyboardFocusWithin || Trilho.IsKeyboardFocusWithin) BotaoBarra.Focus();
        _modelo.BarraLateral.Alternar();
        Animador.Alternar();
    }

    void AoCarregar(object sender, RoutedEventArgs e)
    {
        PrepararLinhasDaGrade();
        Grade.ItemContainerGenerator.StatusChanged += (_, _) => Dispatcher.BeginInvoke(MedirGrade, System.Windows.Threading.DispatcherPriority.Loaded);
        AplicarAlturas();
        AtualizarFolga();
        _modelo.Grade.LerAsync().SemEsperar();
        AvisarFilaPendente();
    }

    void AoRetomarLote(object sender, RoutedEventArgs e)
    {
        if (RetomarLote.Tag is IReadOnlyList<string> caminhos) _modelo.Grade.MarcarCaminhos(caminhos);
    }

    void Ligar(AcoesGit acoes, DialogosComResumoNaSaida dialogos)
    {
        _pedidos.Pedido += AoPedido;
        acoes.Aviso += (titulo, texto, grave) => Dispatcher.InvokeAsync(() => Notificar(titulo, texto, grave));
        void AoReceberResumo(IResumoDoLote resumo) => Dispatcher.InvokeAsync(() =>
        {
            RetomarLote.Tag = resumo.CaminhosParaRetomar;
            RetomarLote.Visibility = resumo.CaminhosParaRetomar.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Cabecalho.InvalidateMeasure();
            if (ServicoDeDialogos.JanelaAtiva() is not { } janela) return;
            var aviso = AvisoDeFimDeLote.De(resumo);
            janela.Avisar(aviso.Titulo, aviso.Texto, aviso.Aparencia);
        });
        dialogos.ResumoPronto += AoReceberResumo;
        Closed += (_, _) => dialogos.ResumoPronto -= AoReceberResumo;
        _modelo.Saida.Copiar += CopiarTextoDaSaida;
        CampoDaSaida.Ligar(_modelo.Saida.Linhas);
        Closed += (_, _) => CampoDaSaida.Desligar();
        _modelo.Saida.PropertyChanged += AoMudarSaida;
        EspacoDaGrade.SizeChanged += (_, e) => _modelo.Saida.AlturaDisponivel = e.NewSize.Height;
    }

    // Fila de cherry-pick de uma sessão anterior: avisa ao abrir para o usuário retomar pelo menu Mais.
    void AvisarFilaPendente()
    {
        if (!_fila.TemFilaPendente) return;
        var pendentes = _fila.Fila.Pendentes;
        Notificar(Textos.Ler("InterfaceFilaDeCherryPick"),
            Textos.Formatar(pendentes == 1 ? "FilaPendenteUmCommit" : "FilaPendenteCommits", pendentes), false, aviso: true);
    }

    void Notificar(string titulo, string texto, bool grave, bool aviso = false)
    {
        _modelo.Informar($"{titulo}: {texto}");
        Avisar(titulo, texto, grave ? ControlAppearance.Danger : aviso ? ControlAppearance.Caution : ControlAppearance.Success);
    }

    internal void InformarVersaoDisponivel(string versao)
    {
        if (_versaoDisponivel == versao) return;
        _versaoDisponivel = versao;
        TextoDoAvisoDeAtualizacao.Text = Textos.Formatar("AtualizacaoVersaoDisponivel", versao);
        AvisoDeAtualizacao.Visibility = Visibility.Visible;
    }

    void AoAtualizarApp(object sender, RoutedEventArgs e)
    {
        if (_versaoDisponivel is { } versao)
            _janelas.Abrir(JanelaDeConfiguracoes.Id, new PedidoDeAtualizacao(versao));
    }

    void AoDispensarAtualizacao(object sender, RoutedEventArgs e) => AvisoDeAtualizacao.Visibility = Visibility.Collapsed;

    void AoClicarLogo(object sender, MouseButtonEventArgs e) => AlternarBarra();

    void AoClicarFetch(object sender, MouseButtonEventArgs e) => _modelo.FetchAutomatico = !_modelo.FetchAutomatico;

    void AoPedido(string id)
    {
        switch (id)
        {
            case "janela.atualizar": _modelo.Grade.AtualizarAsync().SemEsperar(); break;
            case "janela.buscar-projetos": FocarBusca(); break;
            case "janela.barra-lateral": AlternarBarra(); break;
            case "janela.saida": _modelo.Saida.Alternar(); break;
            case "janela.marcar-todos": _modelo.Grade.MarcarVisiveis(true); break;
            case "janela.limpar-selecao": _modelo.BarraLateral.LimparSelecaoCommand.Execute(null); break;
            case "projetos.gerenciar": _janelas.Abrir(JanelaDeConfiguracoes.Id, JanelaDeConfiguracoes.SecaoProjetos); break;
            case "janela.fetch-automatico": _modelo.FetchAutomatico = !_modelo.FetchAutomatico; break;
            case "janela.regra-checkout": AlternarRegraDeCheckout(); break;
        }
    }

    // ---- pílulas do catálogo ----

    void MontarPilulas()
    {
        foreach (var acao in _modelo.Acoes.Acoes) _pilulas[acao.Definicao.Texto] = CriarPilula(acao);
        MostrarPilulas();
    }

    Pilula CriarPilula(AcaoDaBarra acao)
    {
        var d = acao.Definicao;
        var pilula = new Pilula { Texto = d.Rotulo, Tag = d.Texto, Icone = FabricaDeComandos.Icone(d.Icone), Tom = d.Tom, Preenchida = d.Destaque, IdDoIcone = d.IdPrincipal ?? "pilula:" + d.Texto };
        ToolTipService.SetShowOnDisabled(pilula, true);
        LigarMenuDaPilula(d.Texto, pilula);
        if (d.Texto == OrganizacaoDaBarra.Obrigatoria) LigarTransbordo(acao, pilula);
        if (acao.TemMenu) pilula.Command = new RelayCommand(() => { });
        else pilula.Command = new AsyncRelayCommand(async () => { if (acao.Principal is { } c) await c.ExecutarAsync(); });

        void Atualizar()
        {
            pilula.IsEnabled = acao.Habilitada;
            pilula.ToolTip = acao.Motivo ?? d.Dica ?? d.Rotulo;
            if (acao.TemMenu) pilula.Menu = CriarMenu(acao.Menu);
        }

        acao.PropertyChanged += (_, _) => Atualizar();
        Atualizar();
        return pilula;
    }

    // ---- centro ----

    void AoAdicionarPasta(object sender, RoutedEventArgs e) => _janelas.Abrir(JanelaDeConfiguracoes.Id, AcaoDeCadastro.Adicionar);

    void AoClonarRepositorio(object sender, RoutedEventArgs e) => _janelas.Abrir(JanelaDeConfiguracoes.Id, AcaoDeCadastro.Clonar);
}
