using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes.RebaseInterativo;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>Coluna da direita no plano: o commit selecionado, a mensagem (editável quando o commit final muda de mensagem) e o diff.</summary>
public partial class JanelaRebaseInterativo
{
    readonly LeituraDePrevia _leituraDoDiff = new();
    RevisoesDoDiff? _revisoesDoDetalhe;
    string _hashDaMensagem = "";
    int _posicaoDoComando = -1;

    void MostrarDetalhe(LinhaDoPlano? linha, int selecionadas)
    {
        _hashDaMensagem = "";
        _posicaoDoComando = -1;
        Mensagem.IsReadOnly = true;
        if (linha is null)
        {
            CabecalhoDoCommit.Visibility = Visibility.Collapsed;
            CaixaDeArquivos.Visibility = Visibility.Collapsed;
            LimparDiff(selecionadas > 1 ? Textos.Formatar("RebaseVariosSelecionados", selecionadas) : Textos.Ler("RebaseSelecioneUmCommit"));
            return;
        }
        CabecalhoDoCommit.Visibility = Visibility.Visible;
        AcaoDoCommit.Texto = linha.Acao.Rotulo;
        AcaoDoCommit.Tom = linha.Acao.Tom;
        if (linha.Commit is { } commit) MostrarCommit(linha, commit.Hash);
        else MostrarPassoSemCommit(linha);
    }

    void MostrarCommit(LinhaDoPlano linha, string hash)
    {
        var commit = linha.Commit!;
        DadosDoCommit.Text = linha.DeFora ? $"{commit.Curto} · {commit.Autor} · {commit.Data} · {linha.Procedencia}" : $"{commit.Curto} · {commit.Autor} · {commit.Data}";
        var grupo = _editor!.Resultado.Commits.FirstOrDefault(c => c.Hash == hash || c.Juntos.Any(j => j.Hash == hash));
        Mensagem.Visibility = Visibility.Visible;
        if (grupo is { MensagemEditavel: true })
        {
            _hashDaMensagem = grupo.Hash;
            RotuloDaMensagem.Content = grupo.Hash == hash ? Textos.Ler("RebaseMensagemFinal") : Textos.Ler("RebaseMensagemDoGrupo");
            Mensagem.IsReadOnly = false;
            Mensagem.Text = grupo.Mensagem;
        }
        else
        {
            RotuloDaMensagem.Content = linha.Descartado ? Textos.Ler("RebaseMensagemDescartada") : Textos.Ler("RebaseMensagem");
            Mensagem.Text = _editor.Previa.Mensagens.GetValueOrDefault(hash, commit.Assunto);
        }
        AutomationPropertiesNome(Mensagem, RotuloDaMensagem.Content as string);
        CaixaDeArquivos.Visibility = Visibility.Visible;
        MostrarArquivosDoCommitAsync(hash).SemEsperar();
    }

    void MostrarPassoSemCommit(LinhaDoPlano linha)
    {
        DadosDoCommit.Text = "";
        CaixaDeArquivos.Visibility = Visibility.Collapsed;
        if (linha.Passo.Acao == AcaoDoPasso.Exec)
        {
            _posicaoDoComando = linha.Posicao;
            RotuloDaMensagem.Content = Textos.Ler("RebaseComando");
            Mensagem.Visibility = Visibility.Visible;
            Mensagem.IsReadOnly = false;
            Mensagem.Text = linha.Passo.Comando;
            AutomationPropertiesNome(Mensagem, Textos.Ler("RebaseComando"));
            LimparDiff(Textos.Ler("RebaseExecExplicacao"));
        }
        else
        {
            RotuloDaMensagem.Content = Textos.Ler("RebaseBreakDescricao");
            Mensagem.Visibility = Visibility.Collapsed;
            LimparDiff(Textos.Ler("RebaseBreakExplicacao"));
        }
    }

    static void AutomationPropertiesNome(DependencyObject alvo, string? nome) =>
        System.Windows.Automation.AutomationProperties.SetName(alvo, nome ?? "");

    void AoSairDaMensagem(object sender, RoutedEventArgs e) => GravarMensagem();

    /// <summary>Grava a mensagem ou o comando editado no plano (vira um passo do desfazer).</summary>
    void GravarMensagem()
    {
        if (_editor is null || Mensagem.IsReadOnly) return;
        // A caixa perde o foco no clique em outra linha: a lista só é refeita depois que o clique escolher a linha nova.
        _adiarAtualizacao = true;
        try
        {
            if (_posicaoDoComando >= 0) _editor.DefinirComando(_posicaoDoComando, Mensagem.Text.Trim());
            else if (_hashDaMensagem.Length > 0)
            {
                var padrao = PlanoDeRebase.Montar(_editor.Passos, _editor.Previa.Mensagens, new Dictionary<string, string>())
                    .Commits.FirstOrDefault(c => c.Hash == _hashDaMensagem)?.Mensagem;
                _editor.DefinirMensagem(_hashDaMensagem, Mensagem.Text.Trim() == padrao?.Trim() ? "" : Mensagem.Text);
            }
        }
        finally { _adiarAtualizacao = false; }
    }

    bool _adiarAtualizacao;

    void AoMudarPlano()
    {
        if (_adiarAtualizacao) Dispatcher.BeginInvoke(() => AtualizarPlano(null), System.Windows.Threading.DispatcherPriority.Input);
        else AtualizarPlano(null);
    }

    async Task MostrarArquivosDoCommitAsync(string hash)
    {
        if (_projeto is not { } projeto) return;
        _revisoesDoDetalhe = new RevisoesDoDiff(hash);
        var revisoes = _revisoesDoDetalhe;
        var arquivos = await _servicoDiff.ListarRevisoesAsync(projeto.Caminho, revisoes);
        if (!ReferenceEquals(revisoes, _revisoesDoDetalhe)) return;
        // O arquivo é um record: com o mesmo caminho e estado no commit anterior, a lista manteria a seleção sem avisar a
        // troca, e o diff ficaria o do outro commit. Sem seleção antes, escolher o primeiro sempre lê o diff de novo.
        Arquivos.SelectedIndex = -1;
        Arquivos.ItemsSource = arquivos.EhOk ? arquivos.Valor : [];
        if (!arquivos.EhOk) LimparDiff(arquivos.Erro.Causa);
        else if (arquivos.Valor.Count == 0) LimparDiff(Textos.Ler("RebaseCommitSemArquivos"));
        else Arquivos.SelectedIndex = 0;
    }

    void AoSelecionarArquivo(object sender, SelectionChangedEventArgs e)
    {
        if (Arquivos.SelectedItem is not ArquivoAlterado arquivo || _projeto is not { } projeto
            || _emExecucao && _situacao != SituacaoDoRebase.Editar)
        {
            _leituraDoDiff.Cancelar();
            return;
        }
        var revisoes = _emExecucao ? null : _revisoesDoDetalhe;
        _leituraDoDiff.LerAsync(cancelar => MostrarDiffAsync(projeto.Caminho, arquivo, revisoes, cancelar)).SemEsperar();
    }

    /// <summary>Sem revisões: o diff local da parada em Editar, editável e gravado na pasta.</summary>
    async Task MostrarDiffAsync(string repo, ArquivoAlterado arquivo, RevisoesDoDiff? revisoes, CancellationToken cancelar)
    {
        if (revisoes is not null) Monaco.ConfigurarRevisoes(revisoes);
        else Monaco.ConfigurarEscopoLocal(EscopoDoDiff.Todas);
        Monaco.PermiteEditar = revisoes is null && _situacao == SituacaoDoRebase.Editar;
        var modelo = revisoes is not null ? await _servicoDiff.MontarRevisoesAsync(repo, arquivo, revisoes, cancelar)
            : await _servicoDiff.MontarLocalAsync(repo, arquivo, EscopoDoDiff.Todas, cancelar);
        if (cancelar.IsCancellationRequested || !IsLoaded) return;
        if (!modelo.EhOk)
        {
            LimparDiff(modelo.Erro.Causa);
            return;
        }
        if (modelo.Valor.Motivo != SemTexto.Nao)
        {
            LimparDiff(Textos.Ler("HistoricoArquivoSemDiffDeTexto"));
            return;
        }
        // O WebView2 só inicia com o controle na tela.
        Monaco.Visibility = Visibility.Visible;
        AvisoDoDiff.Visibility = Visibility.Collapsed;
        var iniciou = await Monaco.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (!iniciou)
        {
            LimparDiff(JanelaDiff.SemMonaco);
            return;
        }
        Monaco.Mostrar(arquivo, modelo.Valor);
    }

    void LimparDiff(string aviso)
    {
        _leituraDoDiff.Cancelar();
        Monaco.Limpar();
        Monaco.Visibility = Visibility.Collapsed;
        AvisoDoDiff.Text = aviso;
        AvisoDoDiff.Visibility = Visibility.Visible;
    }
}
