using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Opções de layout de Configurações &gt; Aparência que mudam a tela de projetos: barra de ações flutuante, grade agrupada e
/// linhas detalhadas (a faixa da Saída fica em <see cref="AplicarAlturas"/>). Desligadas, a tela é a de sempre.
/// </summary>
public partial class JanelaPrincipal
{
    const double FolgaPadraoDaBarraFlutuante = 60;

    readonly DispatcherTimer _relogioDosTextos = new() { Interval = TimeSpan.FromSeconds(30) };
    Panel _paiDasPilulas = null!;
    int _posicaoDoRetomar;
    bool _flutuante;
    bool _barraFlutuanteVisivel;
    bool _agrupada;
    bool _detalhadas;
    double _alturaDaBarraFlutuante = FolgaPadraoDaBarraFlutuante;

    void LigarLayoutOpcional(IPreferenciasDeAparencia aparencia)
    {
        _paiDasPilulas = (Panel)BarraDePilulas.Parent;
        _posicaoDoRetomar = ResumoDosProjetos.Children.IndexOf(RetomarLote);
        void AoMudarAparencia(PreferenciasDeAparencia p)
        {
            if (Dispatcher.CheckAccess()) AplicarLayout(p);
            else Dispatcher.InvokeAsync(() => AplicarLayout(p));
        }

        AplicarLayout(aparencia.Valor);
        aparencia.Alterado += AoMudarAparencia;
        _modelo.Grade.PropertyChanged += AoMudarMarcacao;
        BarraFlutuante.SizeChanged += (_, _) => AtualizarFolga();
        // "há 3 min" envelhece: a faixa da Saída e a Atividade da lateral releem o tempo de tempos em tempos.
        _relogioDosTextos.Tick += (_, _) => _modelo.AtualizarTempos();
        _relogioDosTextos.Start();
        Closed += (_, _) =>
        {
            aparencia.Alterado -= AoMudarAparencia;
            _modelo.Grade.PropertyChanged -= AoMudarMarcacao;
            _relogioDosTextos.Stop();
        };
    }

    void AplicarLayout(PreferenciasDeAparencia p)
    {
        if (p.BarraDeAcoesFlutuante != _flutuante) TrocarLugarDasAcoes(p.BarraDeAcoesFlutuante);
        if (p.AgruparProjetosPorGrupo != _agrupada) Agrupar(p.AgruparProjetosPorGrupo);
        if (p.LinhasDetalhadas != _detalhadas) Detalhar(p.LinhasDetalhadas);
        if (p.BuscaUnica != _buscaUnica) AplicarBuscaUnica(p.BuscaUnica);
        AplicarPreferenciaDaAtividade(p.PainelDeAtividades);
    }

    // ---- barra de ações flutuante ----

    /// <summary>
    /// Move as mesmas pílulas (e o "Marcar falhos") entre o cartão do cabeçalho e a barra flutuante: o catálogo, os menus e a
    /// personalização da barra seguem valendo, sem uma segunda lista de comandos.
    /// </summary>
    void TrocarLugarDasAcoes(bool flutuante)
    {
        _flutuante = flutuante;
        if (flutuante)
        {
            _paiDasPilulas.Children.Remove(BarraDePilulas);
            HospedeDaBarraFlutuante.Child = BarraDePilulas;
            ResumoDosProjetos.Children.Remove(RetomarLote);
            ContadorFlutuante.Children.Add(RetomarLote);
        }
        else
        {
            HospedeDaBarraFlutuante.Child = null;
            _paiDasPilulas.Children.Add(BarraDePilulas);
            ContadorFlutuante.Children.Remove(RetomarLote);
            ResumoDosProjetos.Children.Insert(Math.Min(_posicaoDoRetomar, ResumoDosProjetos.Children.Count), RetomarLote);
        }

        AcoesDosProjetos.Visibility = flutuante ? Visibility.Collapsed : Visibility.Visible;
        Cabecalho.AcoesFlutuantes = flutuante;
        AtualizarLinhaDoTitulo();
        // Na barra flutuante as pílulas mantêm o nome e quebram em linhas; no cabeçalho seguem a regra de sempre.
        BarraDePilulas.SempreComNome = flutuante;
        BarraDePilulas.EsquecerLarguras();
        MostrarBarraFlutuante(flutuante && _modelo.Grade.QuantidadeMarcada > 0, animar: false);
        AtualizarFolga();
    }

    void AoMudarMarcacao(object? origem, PropertyChangedEventArgs e)
    {
        if (_flutuante && e.PropertyName == nameof(GradeDeProjetosViewModel.QuantidadeMarcada))
            MostrarBarraFlutuante(_modelo.Grade.QuantidadeMarcada > 0, animar: true);
    }

    void MostrarBarraFlutuante(bool mostrar, bool animar)
    {
        if (mostrar == _barraFlutuanteVisivel && (mostrar || BarraFlutuante.Visibility == Visibility.Collapsed)) return;
        _barraFlutuanteVisivel = mostrar;
        if (!mostrar && BarraFlutuante.IsKeyboardFocusWithin) Grade.Focus();
        BarraFlutuante.IsHitTestVisible = mostrar;
        if (mostrar) BarraFlutuante.Visibility = Visibility.Visible;
        AtualizarFolga();

        var duracao = animar ? Animacao.Movimento(Animacao.Media) : new Duration(TimeSpan.Zero);
        var opacidade = new DoubleAnimation(mostrar ? 1 : 0, duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (!mostrar)
            opacidade.Completed += (_, _) =>
            {
                if (!_barraFlutuanteVisivel) BarraFlutuante.Visibility = Visibility.Collapsed;
            };
        BarraFlutuante.BeginAnimation(OpacityProperty, opacidade);
        DeslocamentoDaBarraFlutuante.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(mostrar ? 0 : 16, duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>
    /// Com a opção ligada, a Saída conta com a altura da barra no pé da grade (marcada ou não, para ela não pular a cada
    /// clique). As linhas só param acima da barra quando ela aparece: sem projeto marcado, a grade usa o pé inteiro, em vez
    /// de deixar uma faixa vazia entre a última linha e a Saída.
    /// </summary>
    void AtualizarFolga()
    {
        var folga = 0.0;
        if (_flutuante)
        {
            if (BarraFlutuante.Visibility == Visibility.Visible && BarraFlutuante.ActualHeight > 0)
                _alturaDaBarraFlutuante = BarraFlutuante.ActualHeight + BarraFlutuante.Margin.Bottom + 6;
            folga = _alturaDaBarraFlutuante;
        }

        _modelo.Saida.FolgaDaGrade = folga;
        var reservada = _barraFlutuanteVisivel ? folga : 0;
        // O véu cobre só a faixa reservada: rolada até o fim, a última linha fica acima dele, inteira.
        VeuDaBarraFlutuante.Height = reservada;
        if (Visuais.Descendentes(Grade).OfType<ScrollContentPresenter>().FirstOrDefault() is { Content: FrameworkElement linhas })
            linhas.Margin = new Thickness(0, 0, 0, reservada);
    }

    // ---- grade agrupada ----

    /// <summary>
    /// Agrupa pelo grupo principal, na ordem da lateral; dentro do grupo vale a ordem manual (a da coleção). A grade continua
    /// virtualizada (<c>IsVirtualizingWhenGrouping</c>) e o arraste só reordena dentro do grupo.
    /// </summary>
    void Agrupar(bool agrupar)
    {
        _agrupada = agrupar;
        Grade.Items.GroupDescriptions.Clear();
        Grade.GroupStyle.Clear();
        if (agrupar)
        {
            Grade.GroupStyle.Add((GroupStyle)FindResource("GruposDaGrade"));
            Grade.Items.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ItemDeProjeto.Grupo)) { CustomSort = OrdemDosGrupos.Instancia });
        }

        Dispatcher.BeginInvoke(() => { AtualizarFolga(); MedirGrade(); }, DispatcherPriority.Loaded);
    }

    sealed class OrdemDosGrupos : IComparer
    {
        public static readonly OrdemDosGrupos Instancia = new();

        public int Compare(object? x, object? y) => Ordem(x).CompareTo(Ordem(y));

        static int Ordem(object? grupo) => (grupo as CollectionViewGroup)?.Name is GrupoDaGrade g ? g.Ordem : int.MaxValue;
    }

    // ---- Saída em faixa ----

    /// <summary>Recolhida com a opção ligada: a faixa mostra o resumo da última operação e "Abrir log" no lugar do título e dos botões.</summary>
    void AplicarFaixaDaSaida(bool faixa)
    {
        LinhaDoCabecalhoDaSaida.Height = new GridLength(faixa ? CalculoDeAlturas.SaidaEmFaixa - 2 : 30);
        FaixaDaSaida.Visibility = faixa ? Visibility.Visible : Visibility.Collapsed;
        TituloDaSaida.Visibility = faixa ? Visibility.Collapsed : Visibility.Visible;
        if (faixa) UltimaLinhaDaSaida.Visibility = Visibility.Collapsed;
        else UltimaLinhaDaSaida.ClearValue(VisibilityProperty);
        AbrirLog.Visibility = faixa ? Visibility.Visible : Visibility.Collapsed;
        BotoesDaSaida.Visibility = faixa ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- Atividade da lateral ----

    /// <summary>Abre a Saída e, depois do layout, rola até o resumo daquela operação (se ele ainda está na Saída).</summary>
    void AoClicarAtividade(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ItemDeAtividade item) return;
        if (_atividadeAtiva)
        {
            DetalhesDaAtividade.LimparFiltros();
            MostrarAtividade(item.Registro);
            return;
        }
        _modelo.Saida.Abrir();
        Dispatcher.BeginInvoke(() => CampoDaSaida.RolarAte(item.Registro.TituloNaSaida), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Com a busca única e as ações flutuantes, a linha do título ficaria só com "Projetos": busca, Atualizar status e ações estão
    /// em outro lugar. Ela some e a grade sobe, com o mesmo respiro abaixo da busca.
    /// </summary>
    void AtualizarLinhaDoTitulo()
    {
        var vazia = _buscaUnica && _flutuante;
        Cabecalho.Visibility = vazia ? Visibility.Collapsed : Visibility.Visible;
        AreaDeGrade.Margin = new Thickness(16, vazia ? 12 : 0, 16, 0);
        // A altura da grade e da Saída vem do EspacoDaGrade: sem a mesma margem nele, a Saída descia 12 px para baixo da barra de status.
        EspacoDaGrade.Margin = new Thickness(0, vazia ? 12 : 0, 0, 0);
    }

    // ---- linhas detalhadas ----

    void Detalhar(bool detalhar)
    {
        _detalhadas = detalhar;
        ColunaProjeto.MinWidth = detalhar ? 165 : 65;
        ColunaSituacao.MinWidth = detalhar ? 200 : 65;
        ColunaProjeto.CellTemplate = (DataTemplate)FindResource(detalhar ? "CelulaProjetoDetalhada" : "CelulaProjeto");
        ColunaBranch.CellTemplate = (DataTemplate)FindResource(detalhar ? "CelulaBranchDetalhada" : "CelulaBranch");
        AtualizarColunas();
        Dispatcher.BeginInvoke(MedirGrade, DispatcherPriority.Loaded);
    }
}
