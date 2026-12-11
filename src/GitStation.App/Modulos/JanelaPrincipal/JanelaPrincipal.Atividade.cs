using System.Windows;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    bool _atividadeAtiva;
    bool _exibirAtividade;
    RegistroDeAtividade? _logDoLoteExibido;

    void LigarPainelDeAtividade(AtividadeDaSessao atividade, AcoesDeEdicaoGit edicaoGit)
    {
        void Atualizar() => Dispatcher.InvokeAsync(() =>
        {
            if (_atividadeAtiva) DetalhesDaAtividade.Exibir(atividade.Historico, _logDoLoteExibido ?? atividade.Ultimo);
        });
        DetalhesDaAtividade.Carregar += preferido => DetalhesDaAtividade.Exibir(atividade.Historico, preferido);
        DetalhesDaAtividade.AbrirLog += MostrarLogDoLote;
        DetalhesDaAtividade.AbrirSaidaAoVivo += MostrarSaidaAoVivo;
        DetalhesDaAtividade.Recolher += () =>
        {
            _modelo.Saida.Alternar();
            AbrirAtividade.Focus();
        };
        DetalhesDaAtividade.SelecionarParaRetomar += caminhos => _modelo.Grade.MarcarCaminhos(caminhos);
        DetalhesDaAtividade.ConfigurarRemoto += edicaoGit.RemotosAsync;
        atividade.Mudou += Atualizar;
        Closed += (_, _) => atividade.Mudou -= Atualizar;
    }

    void AplicarPreferenciaDaAtividade(bool ativa)
    {
        if (_atividadeAtiva == ativa) return;
        _atividadeAtiva = _exibirAtividade = ativa;
        if (ativa) DetalhesDaAtividade.Recarregar();
        else LimparLogDoLote();
        AtualizarVisibilidadeDaAtividade();
    }

    void AtualizarVisibilidadeDaAtividade()
    {
        var mostrar = _atividadeAtiva && _exibirAtividade && !_modelo.Saida.Recolhida;
        var mostrarLog = _atividadeAtiva && _logDoLoteExibido is not null && !_modelo.Saida.Recolhida;
        DetalhesDaAtividade.Visibility = mostrar ? Visibility.Visible : Visibility.Collapsed;
        PainelDoLogDoLote.Visibility = mostrarLog ? Visibility.Visible : Visibility.Collapsed;
        PainelDaSaida.Visibility = mostrar || mostrarLog ? Visibility.Collapsed : Visibility.Visible;
        AbrirAtividade.Visibility = _atividadeAtiva ? Visibility.Visible : Visibility.Collapsed;
    }

    void MostrarAtividade(RegistroDeAtividade? registro)
    {
        LimparLogDoLote();
        _exibirAtividade = true;
        DetalhesDaAtividade.Recarregar(registro);
        _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
        DetalhesDaAtividade.Focar();
    }

    void MostrarLogDoLote(RegistroDeAtividade registro)
    {
        _exibirAtividade = false;
        _logDoLoteExibido = registro;
        TituloDoLogDoLote.Text = Textos.Formatar("AtividadeTituloLog", ApresentacaoDaAtividade.Titulo(registro), registro.Quando.ToLocalTime());
        LogDoLote.ExibirHistorico(registro.Log);
        LogDoLote.Visibility = registro.Log.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LogIndisponivel.Visibility = registro.Log.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CopiarLogDoLote.IsEnabled = registro.Log.Count > 0;
        _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
        if (LogDoLote.IsVisible) LogDoLote.Focus();
        else VoltarDoLog.Focus();
    }

    void LimparLogDoLote()
    {
        if (_logDoLoteExibido is null) return;
        _logDoLoteExibido = null;
        LogDoLote.ExibirHistorico([]);
    }

    void MostrarSaidaAoVivo()
    {
        _exibirAtividade = false;
        LimparLogDoLote();
        _modelo.Saida.Abrir();
        AtualizarVisibilidadeDaAtividade();
        AbrirAtividade.Focus();
    }

    void AoCopiarLogDoLote(object sender, RoutedEventArgs e)
    {
        if (_logDoLoteExibido is { Log.Count: > 0 } registro)
            CopiarTextoDaSaida(string.Join(Environment.NewLine, registro.Log.Select(l => l.Texto)));
    }

    void AoAbrirSaidaAoVivo(object sender, RoutedEventArgs e) => MostrarSaidaAoVivo();

    void AoRecolherLogDoLote(object sender, RoutedEventArgs e)
    {
        LimparLogDoLote();
        _modelo.Saida.Alternar();
        AbrirAtividade.Focus();
    }

    void AoAbrirAtividade(object sender, RoutedEventArgs e) => MostrarAtividade(_logDoLoteExibido);
}
