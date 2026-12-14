using System.Windows;
using System.Windows.Media;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Vistas do painel inferior, na ordem do seletor.</summary>
enum VistaDoPainel { Saida, Atividade, Log }

public partial class JanelaPrincipal
{
    bool _atividadeAtiva;
    VistaDoPainel _vista = VistaDoPainel.Saida;
    RegistroDeAtividade? _logDoLoteExibido;
    AtividadeDaSessao? _atividade;
    IServicoDeDialogos? _dialogosDaAtividade;
    bool _sincronizandoSeletor;

    void LigarPainelDeAtividade(AtividadeDaSessao atividade, AcoesDeEdicaoGit edicaoGit, IServicoDeDialogos dialogos)
    {
        (_atividade, _dialogosDaAtividade) = (atividade, dialogos);
        void Atualizar() => Dispatcher.InvokeAsync(() =>
        {
            if (_atividadeAtiva) DetalhesDaAtividade.Exibir(atividade.Historico, _logDoLoteExibido ?? atividade.Ultimo);
            AtualizarAcoesDoPainel();
        });
        DetalhesDaAtividade.Carregar += preferido => DetalhesDaAtividade.Exibir(atividade.Historico, preferido);
        DetalhesDaAtividade.SelecaoMudou += AtualizarAcoesDoPainel;
        DetalhesDaAtividade.SelecionarParaRetomar += caminhos => _modelo.Grade.MarcarCaminhos(caminhos);
        DetalhesDaAtividade.ConfigurarRemoto += edicaoGit.RemotosAsync;
        atividade.Mudou += Atualizar;
        Closed += (_, _) => atividade.Mudou -= Atualizar;
    }

    void AplicarPreferenciaDaAtividade(bool ativa)
    {
        if (_atividadeAtiva == ativa) return;
        _atividadeAtiva = ativa;
        _vista = ativa ? VistaDoPainel.Atividade : VistaDoPainel.Saida;
        if (ativa) DetalhesDaAtividade.Recarregar();
        else LimparLogDoLote();
        AtualizarVisibilidadeDaAtividade();
    }

    /// <summary>
    /// Mostra o corpo, o título e as ações da vista atual. Recolhida, só o cabeçalho fica à vista (o da vista atual); o seletor e o
    /// botão de recolher não mudam de lugar entre as vistas.
    /// </summary>
    void AtualizarVisibilidadeDaAtividade()
    {
        var vista = _atividadeAtiva ? _vista : VistaDoPainel.Saida;
        var faixa = FaixaDaSaida.Visibility == Visibility.Visible;
        PainelDaSaida.Visibility = Visivel(vista == VistaDoPainel.Saida);
        DetalhesDaAtividade.Visibility = Visivel(vista == VistaDoPainel.Atividade && !_modelo.Saida.Recolhida);
        PainelDoLogDoLote.Visibility = Visivel(vista == VistaDoPainel.Log && !_modelo.Saida.Recolhida);
        TituloDaSaida.Visibility = Visivel(!faixa && vista == VistaDoPainel.Saida);
        TituloDaAtividade.Visibility = Visivel(!faixa && vista == VistaDoPainel.Atividade);
        TituloDoLogDoLote.Visibility = Visivel(!faixa && vista == VistaDoPainel.Log);
        if (faixa || vista != VistaDoPainel.Saida) UltimaLinhaDaSaida.Visibility = Visibility.Collapsed;
        else UltimaLinhaDaSaida.ClearValue(VisibilityProperty);
        AcoesDaSaida.Visibility = Visivel(!faixa && vista == VistaDoPainel.Saida);
        // Sem o seletor, a Saída fica como era: 4 px entre Limpar e o botão de recolher.
        AcoesDaSaida.Margin = new Thickness(12, 0, _atividadeAtiva ? 8 : 4, 0);
        AcoesDaAtividade.Visibility = Visivel(!faixa && vista == VistaDoPainel.Atividade);
        CopiarLogDoLote.Visibility = Visivel(!faixa && vista == VistaDoPainel.Log);
        SeletorDeVistas.Visibility = Visivel(_atividadeAtiva);
        _sincronizandoSeletor = true;
        VistaSaida.IsChecked = vista == VistaDoPainel.Saida;
        VistaAtividade.IsChecked = vista == VistaDoPainel.Atividade;
        VistaLog.IsChecked = vista == VistaDoPainel.Log;
        _sincronizandoSeletor = false;
        AtualizarAcoesDoPainel();
    }

    static Visibility Visivel(bool visivel) => visivel ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>"Log" abre o log do item selecionado na Atividade ou, sem seleção, o da última operação.</summary>
    RegistroDeAtividade? AlvoDoLog => DetalhesDaAtividade.Selecionada ?? _atividade?.Ultimo;

    void AtualizarAcoesDoPainel()
    {
        RetomarAtividade.IsEnabled = DetalhesDaAtividade.PodeRetomar;
        LimparAtividade.IsEnabled = _atividade?.Historico.Count > 0;
        VistaLog.IsEnabled = _vista == VistaDoPainel.Log || AlvoDoLog is not null;
    }

    void MostrarAtividade(RegistroDeAtividade? registro)
    {
        LimparLogDoLote();
        _vista = VistaDoPainel.Atividade;
        DetalhesDaAtividade.Recarregar(registro);
        _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
        DetalhesDaAtividade.Focar();
    }

    void MostrarLogDoLote(RegistroDeAtividade registro)
    {
        _vista = VistaDoPainel.Log;
        _logDoLoteExibido = registro;
        TituloDoLogDoLote.Text = Textos.Formatar("AtividadeTituloLog", ApresentacaoDaAtividade.Titulo(registro), registro.Quando.ToLocalTime());
        LogDoLote.ExibirHistorico(registro.Log);
        MolduraDoLog.Visibility = registro.Log.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LogIndisponivel.Visibility = registro.Log.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CopiarLogDoLote.IsEnabled = registro.Log.Count > 0;
        _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
        if (LogDoLote.IsVisible) LogDoLote.Focus();
        else VistaLog.Focus();
    }

    void LimparLogDoLote()
    {
        if (_logDoLoteExibido is null) return;
        _logDoLoteExibido = null;
        LogDoLote.ExibirHistorico([]);
    }

    void MostrarSaidaAoVivo()
    {
        _vista = VistaDoPainel.Saida;
        LimparLogDoLote();
        _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
        VistaSaida.Focus();
    }

    void AoCopiarLogDoLote(object sender, RoutedEventArgs e)
    {
        if (_logDoLoteExibido is { Log.Count: > 0 } registro)
            CopiarTextoDaSaida(string.Join(Environment.NewLine, registro.Log.Select(l => l.Texto)));
    }

    void AoRetomarAtividade(object sender, RoutedEventArgs e) => DetalhesDaAtividade.Retomar();

    /// <summary>
    /// Limpar é irreversível (o histórico sai do arquivo): pede confirmação com quantas saem. As que têm o que retomar ficam, a não
    /// ser que a caixa "Remover também" seja marcada; se só houver delas, a caixa é o que habilita o Limpar.
    /// </summary>
    async void AoLimparAtividade(object sender, RoutedEventArgs e)
    {
        if (_atividade is not { } atividade || _dialogosDaAtividade is not { } dialogos) return;
        var (removiveis, paraRetomar) = atividade.ContarParaLimpar();
        if (removiveis + paraRetomar == 0) return;
        var mensagem = removiveis switch
        {
            0 => paraRetomar == 1 ? Textos.Ler("AtividadeLimparSoRetomarUma") : Textos.Formatar("AtividadeLimparSoRetomarVarias", paraRetomar),
            1 => Textos.Ler("AtividadeLimparUma"),
            _ => Textos.Formatar("AtividadeLimparVarias", removiveis),
        };
        if (removiveis > 0 && paraRetomar > 0)
            mensagem += "\n\n" + (paraRetomar == 1 ? Textos.Ler("AtividadeLimparFicaUma") : Textos.Formatar("AtividadeLimparFicamVarias", paraRetomar));
        var opcao = paraRetomar == 0 ? null : new OpcaoDaPrevia(paraRetomar == 1 ? Textos.Ler("AtividadeLimparIncluirUma")
            : Textos.Formatar("AtividadeLimparIncluirVarias", paraRetomar), obrigatoria: removiveis == 0);
        var previa = new Previa(Textos.Ler("AtividadeLimpar"), mensagem, [])
        { Destrutiva = true, Confirmar = Textos.Ler("AtividadeLimparConfirmar"), Opcao = opcao };
        if (!await dialogos.ConfirmarAsync(previa)) return;
        atividade.Limpar(incluirParaRetomar: opcao?.Marcada == true);
        DetalhesDaAtividade.Recarregar();
        AtualizarAcoesDoPainel();
        // Desabilitado, o botão perde o foco: o teclado segue no segmento Atividade, ao lado.
        if (LimparAtividade.IsEnabled) LimparAtividade.Focus();
        else VistaAtividade.Focus();
    }

    /// <summary>
    /// Pelo Checked (e não pelo Click), a troca vale para mouse, Espaço e o Toggle da UI Automation. O IsChecked que o código
    /// sincroniza não conta como escolha.
    /// </summary>
    void AoMarcarVista(object sender, RoutedEventArgs e)
    {
        if (_sincronizandoSeletor) return;
        if (sender == VistaSaida) MostrarSaidaAoVivo();
        else if (sender == VistaAtividade) MostrarAtividade(_logDoLoteExibido);
        else if (AlvoDoLog is { } registro) MostrarLogDoLote(registro);
        else AtualizarVisibilidadeDaAtividade();
    }

    /// <summary>
    /// Clicar no segmento já marcado não desmarca: a vista atual continua marcada. Com o painel recolhido (ou em faixa), o clique
    /// abre o painel nessa vista, como fazia o botão Atividade.
    /// </summary>
    void AoDesmarcarVista(object sender, RoutedEventArgs e)
    {
        if (_sincronizandoSeletor) return;
        if (_modelo.Saida.Recolhida) _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
    }

    /// <summary>Clique no espaço entre os segmentos não conta como clique no cabeçalho (que recolhe ou abre o painel).</summary>
    bool DentroDoSeletor(DependencyObject origem) => origem is Visual v && SeletorDeVistas.IsAncestorOf(v);
}
