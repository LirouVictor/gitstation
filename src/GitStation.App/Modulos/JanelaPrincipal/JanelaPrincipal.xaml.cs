using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.Core.Comandos;
using GitStation.Core.CherryPick;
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
    void AoRedimensionarContornoDaGrade(object sender, SizeChangedEventArgs e)
    {
        var camadas = (Grid)sender;
        var raio = ContornoDaGrade.CornerRadius.TopLeft;
        camadas.Clip = new RectangleGeometry(new Rect(e.NewSize), raio, raio);
    }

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

    void CopiarTextoDaSaida(string texto)
    {
        try { Clipboard.SetText(texto); }
        catch (System.Runtime.InteropServices.ExternalException) { Notificar("Copiar", Textos.Ler("CopiaAreaDeTransferenciaOcupada"), true); }
    }

    /// <summary>
    /// Aplica o que o usuário escolheu no cabeçalho. Projeto nunca some. Pasta não é coluna: <see cref="PreferenciasDaJanela.MostrarPasta"/>
    /// mostra ou esconde a segunda linha da célula Projeto. Versão só aparece quando algum projeto tem de onde ler a versão. Toda mudança
    /// de visibilidade das colunas passa por aqui: um método à parte para uma coluna desfazia a escolha do usuário (ou era desfeito por este).
    /// </summary>
    void AtualizarColunas()
    {
        var valor = _preferencias.Valor;
        var ocultas = valor.ColunasOcultas ?? [];
        foreach (var coluna in Grade.Columns)
        {
            var id = PreferenciasDeColunas.GetId(coluna);
            if (id is "" or IdDaColunaProjeto) continue;
            var disponivel = id != IdDaColunaVersao || _modelo.Grade.TemFonteDeVersao;
            coluna.Visibility = disponivel && !ocultas.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
        }
        Resources["Grade.PastaNaLinha"] = valor.MostrarPasta ? Visibility.Visible : Visibility.Collapsed;
    }

    const string IdDaColunaProjeto = "projeto";
    const string IdDaColunaVersao = "versao";

    /// <summary>
    /// Botão direito no cabeçalho da grade: mostrar ou ocultar cada coluna (menos Projeto), na ordem em que aparecem, e por último a
    /// pasta embaixo do nome do projeto.
    /// </summary>
    void PreencherMenuDoCabecalho(System.Windows.Controls.ContextMenu menu)
    {
        menu.Items.Clear();
        var ocultas = _preferencias.Valor.ColunasOcultas ?? [];
        foreach (var coluna in Grade.Columns.OrderBy(c => c.DisplayIndex))
        {
            var id = PreferenciasDeColunas.GetId(coluna);
            if (id is "" or IdDaColunaProjeto || (id == IdDaColunaVersao && !_modelo.Grade.TemFonteDeVersao)) continue;
            var item = new Wpf.Ui.Controls.MenuItem
            {
                Header = coluna.Header,
                IsCheckable = true,
                StaysOpenOnClick = true,
                IsChecked = !ocultas.Contains(id),
            };
            item.Click += (_, _) =>
            {
                var mostrar = item.IsChecked;
                _preferencias.Alterar(p => p with
                {
                    ColunasOcultas = mostrar ? [.. (p.ColunasOcultas ?? []).Where(o => o != id)] : [.. (p.ColunasOcultas ?? []).Where(o => o != id).Append(id)],
                });
                AtualizarColunas();
            };
            menu.Items.Add(item);
        }

        var pasta = new Wpf.Ui.Controls.MenuItem
        {
            Header = Textos.Ler("Pasta"),
            IsCheckable = true,
            StaysOpenOnClick = true,
            IsChecked = _preferencias.Valor.MostrarPasta,
            ToolTip = Textos.Ler("GradePastaEmbaixoDoNome"),
        };
        pasta.Click += (_, _) =>
        {
            _preferencias.Alterar(p => p with { MostrarPasta = pasta.IsChecked });
            AtualizarColunas();
        };
        menu.Items.Add(pasta);
        menu.Items.Add(new System.Windows.Controls.Separator());
        var restaurar = Grade.LayoutDasColunas!.ItemParaRestaurar();
        restaurar.Click += (_, _) =>
        {
            _preferencias.Alterar(p => p with { ColunasOcultas = null, MostrarPasta = true });
            AtualizarColunas();
        };
        menu.Items.Add(restaurar);
        menu.Items.Add(Entrada(Textos.Ler("GradeRestaurarOrdem"), "ArrowUndo", _modelo.Grade.RestaurarOrdem));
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

    // ---- barra lateral ----

    void AoAlternarBarra(object sender, RoutedEventArgs e) => AlternarBarra();

    void AoClicarGrupo(object sender, MouseButtonEventArgs e)
    {
        if (_ignorarCliqueDoGrupo) return;
        if (((FrameworkElement)sender).DataContext is ItemDeGrupo grupo)
            _modelo.BarraLateral.AlternarGrupo(grupo, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }

    void AoMudarConfiguracoes(object? sender, EventArgs e) => Dispatcher.Invoke(AtualizarRegraDeCheckout);

    void AtualizarRegraDeCheckout()
    {
        var ligada = _configuracoes.Atual.RegraDeCheckout.Ligada;
        var estado = Textos.Ler(ligada ? "RegraLigada" : "RegraDesligada");
        _atualizandoInterruptorDaRegra = true;
        try { InterruptorDaRegra.IsChecked = ligada; }
        finally { _atualizandoInterruptorDaRegra = false; }
        AtalhoRegraCompacto.Tag = ligada; // no trilho, o fundo de seleção marca "ligada", como o Fetch automático
        AtalhoRegraCompacto.ToolTip = Textos.Formatar("RegraDica", estado);
        System.Windows.Automation.AutomationProperties.SetName(AtalhoRegraCompacto, Textos.Formatar("RegraNomeAcessivel", estado));
    }

    void AoAlternarRegraDeCheckout(object sender, MouseButtonEventArgs e) => AlternarRegraDeCheckout();

    void AlternarRegraDeCheckout() =>
        DefinirRegraDeCheckout(!_configuracoes.Atual.RegraDeCheckout.Ligada);

    void AoMudarInterruptorDaRegra(object sender, RoutedEventArgs e)
    {
        if (!_atualizandoInterruptorDaRegra)
            DefinirRegraDeCheckout(InterruptorDaRegra.IsChecked == true);
    }

    void DefinirRegraDeCheckout(bool ligada)
    {
        var atual = _configuracoes.Atual;
        if (atual.RegraDeCheckout.Ligada == ligada) return;
        var regra = atual.RegraDeCheckout with { Ligada = ligada };
        if (ligada && regra.Validar() is not null)
        {
            AtualizarRegraDeCheckout();
            _janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id, Configuracoes.JanelaDeConfiguracoes.SecaoRegrasDeCheckout);
            return;
        }

        var resultado = _configuracoes.Salvar(atual with { RegraDeCheckout = regra });
        if (!resultado.EhOk) Notificar(Textos.Ler("RegraCheckout"), resultado.Erro.ToString(), true);
        AtualizarRegraDeCheckout();
    }

    void AoClicarStash(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is StashDaLateral item) _ = _acoes.VerStashesDoProjetoAsync(item.Projeto);
    }

    void AoClicarCabecalhoEsquecidos(object sender, MouseButtonEventArgs e) =>
        _modelo.BarraLateral.EsquecidosRecolhidos = !_modelo.BarraLateral.EsquecidosRecolhidos;

    void AoClicarMaisStashes(object sender, MouseButtonEventArgs e) => _modelo.BarraLateral.TodosOsStashes = !_modelo.BarraLateral.TodosOsStashes;

    void AoClicarBranchesParaLimpar(object sender, MouseButtonEventArgs e) =>
        _ = _manutencao.LimparSobrasAsync(_modelo.BarraLateral.ProjetosParaLimpar);

    void AoClicarConfiguracoes(object sender, MouseButtonEventArgs e) =>
        _janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id);

    // ---- centro ----

    void AoAdicionarPasta(object sender, RoutedEventArgs e) => _janelas.Abrir(JanelaDeConfiguracoes.Id, AcaoDeCadastro.Adicionar);

    void AoClonarRepositorio(object sender, RoutedEventArgs e) => _janelas.Abrir(JanelaDeConfiguracoes.Id, AcaoDeCadastro.Clonar);

    void AoMarcarTodos(object sender, RoutedEventArgs e)
    {
        _modelo.Grade.MarcarVisiveis(_modelo.Grade.TodosMarcados != true);
        ((CheckBox)sender).GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    // Clique na linha marca ou desmarca; a caixa cuida de si mesma.
    void AoClicarNaGrade(object sender, MouseButtonEventArgs e)
    {
        _arrastePreparado = null;
        if (e.OriginalSource is not DependencyObject origem || Ancestral<DataGridColumnHeader>(origem) is not null) return;
        // Qualquer clique numa linha (caixa, menu, a própria linha) a torna a atual: a anterior não fica para trás.
        if (Ancestral<DataGridRow>(origem) is { Item: ItemDeProjeto atual }) Grade.SelectedItem = atual;
        // A etiqueta das worktrees troca o estado aqui, no túnel: no MouseDown a grade pega a captura do mouse (seleção por
        // arraste) depois do ToggleButton, que perde o IsPressed e não dá o clique.
        if (Ancestral<ToggleButton>(origem) is { DataContext: ItemDeProjeto { TemWorktrees: true } principal } alternador
            && alternador.Style == FindResource("AlternadorDeWorktrees"))
        {
            principal.WorktreesExpandidas = !principal.WorktreesExpandidas;
            e.Handled = true;
            return;
        }
        if (Ancestral<ButtonBase>(origem) is not null) return;
        if (Ancestral<DataGridRow>(origem) is { Item: ItemDeProjeto item })
        {
            item.Marcado = !item.Marcado;
            e.Handled = true;
        }
    }

    static T? Ancestral<T>(DependencyObject origem) where T : DependencyObject
    {
        for (var atual = origem; atual is not null; atual = atual is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(atual) : LogicalTreeHelper.GetParent(atual))
            if (atual is T achado) return achado;
        return null;
    }

    // As cores de linha entram por cima do estilo da grade do design system, sem copiar o template dele.
    void PrepararLinhasDaGrade()
    {
        var estilo = new Style(typeof(DataGridRow), Grade.RowStyle);
        // A linha atual (clique, clique direito, teclado) não pinta o fundo: no estilo base ela é GradeSel, o mesmo das marcadas, e
        // uma linha desmarcada parecia marcada e ficava assim depois de marcar outras. O teclado mostra a linha pelo contorno de foco;
        // o hover volta depois da seleção, e atenção e marcada vêm por último e prevalecem.
        estilo.Setters.Add(new Setter(FocusVisualStyleProperty, FindResource("Foco.Contorno")));
        var selecionada = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
        selecionada.Setters.Add(new Setter(BackgroundProperty, System.Windows.Media.Brushes.Transparent));
        estilo.Triggers.Add(selecionada);
        var mouse = new Trigger { Property = IsMouseOverProperty, Value = true };
        mouse.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("Tema.GradeHover")));
        estilo.Triggers.Add(mouse);
        estilo.Triggers.Add(Gatilho(nameof(ItemDeProjeto.RequerAtencao), "Fundo.Alterado"));
        estilo.Triggers.Add(Gatilho(nameof(ItemDeProjeto.Marcado), "Tema.GradeSel"));
        Grade.RowStyle = estilo;
    }

    // Passa à Saída a altura real do cabeçalho (mais as bordas da grade) e de uma linha, para a grade não cortar a última.
    void MedirGrade()
    {
        if (Visuais.Descendentes(Grade).OfType<DataGridColumnHeadersPresenter>().FirstOrDefault() is not { ActualHeight: > 0 } cabecalho) return;
        var bordas = Grade.BorderThickness.Top + Grade.BorderThickness.Bottom;
        _modelo.Saida.AlturaDoCabecalho = cabecalho.ActualHeight + bordas;
        // Pelo item, não pelo índice: agrupada, o índice 0 do gerador é o grupo, não a linha.
        if (Grade.Items.Count > 0 && Grade.ItemContainerGenerator.ContainerFromItem(Grade.Items[0]) is DataGridRow { ActualHeight: > 0 } linha)
            _modelo.Saida.AlturaDaLinha = linha.ActualHeight;
    }

    static DataTrigger Gatilho(string propriedade, string recurso)
    {
        var gatilho = new DataTrigger { Binding = new System.Windows.Data.Binding(propriedade), Value = true };
        gatilho.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension(recurso)));
        return gatilho;
    }

    // ---- Saída ----

    void AoClicarCabecalhoDaSaida(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && (Ancestral<ButtonBase>(origem) is not null || DentroDoSeletor(origem))) return;
        _modelo.Saida.Alternar();
    }

    void AoAlternarSaida(object sender, RoutedEventArgs e) => _modelo.Saida.Alternar();

    void AoArrastarDivisoria(object sender, DragDeltaEventArgs e) => _modelo.Saida.Arrastar(e.VerticalChange);

    void AoSoltarDivisoria(object sender, DragCompletedEventArgs e) => _modelo.Saida.ConcluirArrasto();

    void AoMudarSaida(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SaidaViewModel.AlturaDaGrade) or nameof(SaidaViewModel.AlturaDaSaida) or nameof(SaidaViewModel.Recolhida) or nameof(SaidaViewModel.EmFaixa)) AplicarAlturas();
    }

    void AplicarAlturas()
    {
        var saida = _modelo.Saida;
        AtualizarVisibilidadeDaAtividade();
        if (saida.AlturaDisponivel <= 0) return;
        LinhaDaGrade.Height = new GridLength(saida.AlturaDaGrade);
        LinhaDaSaida.Height = new GridLength(saida.AlturaDaSaida);
        MolduraDaSaida.Visibility = saida.Recolhida ? Visibility.Collapsed : Visibility.Visible;
        AplicarFaixaDaSaida(saida.EmFaixa && saida.Recolhida);
        BotaoSaida.Icone = saida.Recolhida ? SymbolRegular.ChevronUp24 : SymbolRegular.ChevronDown24;
        BotaoSaida.ToolTip = saida.Recolhida ? Textos.Ler("SaidaAbrir") : Textos.Ler("SaidaRecolher");
    }
}
