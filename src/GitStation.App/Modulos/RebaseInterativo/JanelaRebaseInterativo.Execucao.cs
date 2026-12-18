using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes.RebaseInterativo;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>Acompanhamento do rebase: passo a passo, com a parada atual (Editar, Break, conflito, comando) e o que fazer nela.</summary>
public partial class JanelaRebaseInterativo
{
    bool _emExecucao;
    SituacaoDoRebase? _situacao;
    IReadOnlyList<LinhaDoPlano> _linhasDaExecucao = [];
    IReadOnlyList<string> _remotas = [];

    internal SituacaoDoRebase? Situacao => _situacao;

    async void AoIniciar(object sender, RoutedEventArgs e)
    {
        GravarMensagem();
        if (!await VoltarDoTextoAsync()) return;
        if (_editor is not { Erro: null } editor || _projeto is not { } projeto) return;
        if (editor.Previa.ExigePushForcado && !await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("RebaseConfirmarTitulo"),
                Textos.Formatar("RebaseConfirmarPushForcado", string.Join(", ", editor.Previa.Remotas)), [])))
            return;
        var opcoes = new OpcoesDoRebase(Backup.IsChecked == true, Backup.IsChecked == true && EnviarBackup.IsChecked == true);
        var pedido = new PedidoDeRebase(editor.Previa, editor.Passos, editor.MensagensEditadas, opcoes);
        Ocupar(Iniciar, true);
        var resultado = await _execucao.IniciarAsync(projeto.Caminho, pedido);
        Ocupar(Iniciar, false);
        if (!resultado.EhOk)
        {
            await _dialogos.MostrarErroAsync(resultado.Erro);
            return;
        }
        _remotas = editor.Previa.Remotas;
        EntrarNaExecucao(editor.Previa.Plano.Branch, editor.Previa.Commits, editor.Passos);
        await MostrarEstadoAsync(resultado.Valor);
    }

    /// <summary>Rebase do app que ficou pela metade (o app fechou, ou a janela): abre direto na parada.</summary>
    async Task RetomarAsync(PlanoEmAndamento plano)
    {
        if (_projeto is not { } projeto) return;
        EntrarNaExecucao(plano.Branch, plano.Commits, plano.Passos);
        if (await _execucao.EstadoAsync(projeto.Caminho) is { } estado) await MostrarEstadoAsync(estado);
    }

    void EntrarNaExecucao(string branch, IReadOnlyList<CommitResumido> commits, IReadOnlyList<PassoDoPlano> passos)
    {
        _emExecucao = true;
        Title = $"{Textos.Ler("InterfaceRebaseInterativo")} · {_projeto?.Nome} · {branch}";
        var porHash = commits.ToDictionary(c => c.Hash, StringComparer.Ordinal);
        _linhasDaExecucao = [.. passos.Where(p => p.Acao != AcaoDoPasso.Drop)
            .Select((p, i) => new LinhaDoPlano(i, p, porHash.GetValueOrDefault(p.Hash), porHash.GetValueOrDefault(p.Hash)?.Assunto ?? ""))];
        foreach (var elemento in new UIElement[] { BarraDoPlano, Informacoes, PainelDaLista, PainelComoFica, PainelDoTexto, RodapeDoPlano, CabecalhoDoCommit })
            elemento.Visibility = Visibility.Collapsed;
        foreach (var elemento in new UIElement[] { BarraDaExecucao, PainelDaExecucao, RodapeDaExecucao, CaixaDeArquivos })
            elemento.Visibility = Visibility.Visible;
    }

    async Task MostrarEstadoAsync(EstadoDoRebase estado)
    {
        _situacao = estado.Situacao;
        Progresso.Text = estado.Terminou ? Textos.Ler(estado.Situacao == SituacaoDoRebase.Concluido ? "RebaseConcluido" : "RebaseAbortado")
            : Textos.Formatar("RebasePassoDe", Math.Max(estado.Feitos, 1), estado.Total);
        BarraDeProgresso.Maximum = Math.Max(estado.Total, 1);
        BarraDeProgresso.Value = estado.Terminou && estado.Situacao == SituacaoDoRebase.Concluido ? estado.Total : estado.Feitos;
        BackupDaExecucao.Text = estado.Backup.Length > 0 ? Textos.Formatar("RebaseBackupEm", estado.Backup) : "";
        var atual = estado.Terminou ? -1 : estado.Feitos - 1;
        Passos.ItemsSource = _linhasDaExecucao.Select((l, i) => new LinhaDaExecucao(l,
            estado.Terminou && estado.Situacao == SituacaoDoRebase.Concluido || i < atual ? EstadoDaLinha.Feito
            : i == atual ? EstadoDaLinha.Atual : EstadoDaLinha.Pendente)).ToList();
        if (atual >= 0 && atual < _linhasDaExecucao.Count) Passos.ScrollIntoView(Passos.Items[atual]);
        MostrarParada(estado);
        Resultado = string.Join(Environment.NewLine, TituloDaParada.Text, DescricaoDaParada.Text).Trim();
        await MostrarArquivosDaParadaAsync(estado);
    }

    void MostrarParada(EstadoDoRebase estado)
    {
        var commit = _linhasDaExecucao.FirstOrDefault(l => l.Passo.EhCommit && l.Passo.Hash == estado.Passo?.Hash)?.Commit;
        var alvo = commit is null ? estado.Passo?.Comando ?? "" : $"{commit.Curto} {commit.Assunto}";
        var (rotulo, tom, titulo, descricao) = estado.Situacao switch
        {
            SituacaoDoRebase.Editar => (Textos.Ler("RebaseAcaoEditar"), TomDeCor.Amarelo, Textos.Formatar("RebaseParadoEditar", alvo), Textos.Ler("RebaseParadoEditarExplicacao")),
            SituacaoDoRebase.Break => (Textos.Ler("RebaseAcaoBreak"), TomDeCor.Neutro, Textos.Ler("RebaseParadoBreak"), Textos.Ler("RebaseParadoBreakExplicacao")),
            SituacaoDoRebase.Conflito => (Textos.Ler("RebaseConflito"), TomDeCor.Vermelho, Textos.Formatar("RebaseParadoConflito", alvo), Textos.Ler("RebaseParadoConflitoExplicacao")),
            SituacaoDoRebase.ComandoFalhou => (Textos.Ler("RebaseAcaoExec"), TomDeCor.Vermelho, Textos.Formatar("RebaseComandoFalhou", alvo), Textos.Ler("RebaseComandoFalhouExplicacao")),
            SituacaoDoRebase.Concluido => (Textos.Ler("RebaseConcluido"), TomDeCor.Verde, Textos.Ler("RebaseConcluidoTitulo"), DescricaoDoFim(estado)),
            SituacaoDoRebase.Abortado => (Textos.Ler("RebaseAbortado"), TomDeCor.Neutro, Textos.Ler("RebaseAbortadoTitulo"), Textos.Ler("RebaseAbortadoExplicacao")),
            _ => (Textos.Ler("RebaseParado"), TomDeCor.Amarelo, Textos.Ler("RebaseParadoTitulo"), Textos.Ler("RebaseParadoExplicacao")),
        };
        EtiquetaDaParada.Texto = rotulo;
        EtiquetaDaParada.Tom = tom;
        TituloDaParada.Text = titulo;
        DescricaoDaParada.Text = descricao;
        SaidaDaParada.Text = estado.Detalhe;
        // Em Editar e Break a saída do git só repete as instruções dele (git commit --amend...): a tela já explica.
        SaidaDaParada.Visibility = estado.Detalhe.Trim().Length > 0 && estado.Situacao is not (SituacaoDoRebase.Editar or SituacaoDoRebase.Break)
            ? Visibility.Visible : Visibility.Collapsed;
        StatusDaExecucao.Text = "";
        AbrirResolvedor.Visibility = estado.Situacao == SituacaoDoRebase.Conflito ? Visibility.Visible : Visibility.Collapsed;
        MostrarBotoes(estado.Situacao);
    }

    string DescricaoDoFim(EstadoDoRebase estado)
    {
        var partes = new List<string> { estado.Backup.Length > 0 ? Textos.Formatar("RebaseConcluidoComBackup", estado.Backup) : Textos.Ler("RebaseConcluidoSemBackup") };
        if (_remotas.Count > 0) partes.Add(Textos.Formatar("RebaseLembretePush", string.Join(", ", _remotas)));
        return string.Join(" ", partes);
    }

    void MostrarBotoes(SituacaoDoRebase situacao)
    {
        var terminou = situacao is SituacaoDoRebase.Concluido or SituacaoDoRebase.Abortado;
        Abortar.Visibility = terminou ? Visibility.Collapsed : Visibility.Visible;
        Principal.Content = Textos.Ler(situacao switch
        {
            SituacaoDoRebase.Editar => "RebaseSalvarEContinuar",
            _ when terminou => "Fechar",
            _ => "RebaseContinuar",
        });
        var secundario = situacao switch
        {
            SituacaoDoRebase.Editar => "RebaseSeguirSemAlterar",
            SituacaoDoRebase.Conflito or SituacaoDoRebase.Parado => "RebasePularCommit",
            _ => "",
        };
        Secundario.Content = secundario.Length > 0 ? Textos.Ler(secundario) : "";
        Secundario.Visibility = secundario.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    async Task MostrarArquivosDaParadaAsync(EstadoDoRebase estado)
    {
        if (_projeto is not { } projeto) return;
        Arquivos.ItemsSource = null;
        if (estado.Situacao == SituacaoDoRebase.Editar)
        {
            var preparado = await _execucao.PrepararEdicaoAsync(projeto.Caminho);
            if (!preparado.EhOk) StatusDaExecucao.Text = preparado.Erro.Causa;
            await RecarregarArquivosDaEdicaoAsync();
        }
        else if (estado.Situacao == SituacaoDoRebase.Conflito)
        {
            var conflitos = estado.Arquivos.Select(a => new ArquivoAlterado(a, TipoAlteracao.EmConflito)).ToList();
            Arquivos.ItemsSource = await _servicoDiff.IncluirContagensAsync(projeto.Caminho, conflitos, EscopoDoDiff.Todas);
            LimparDiff(Textos.Ler("RebaseConflitoNoResolvedor"));
        }
        else
        {
            CaixaDeArquivos.Visibility = Visibility.Collapsed;
            LimparDiff(estado.Terminou ? "" : Textos.Ler("RebaseSemArquivosNaParada"));
            return;
        }
        CaixaDeArquivos.Visibility = Visibility.Visible;
    }

    /// <summary>Em Editar: as mudanças do commit parado (diff contra o pai), editáveis. Volta aqui quando o editor grava.</summary>
    async Task RecarregarArquivosDaEdicaoAsync()
    {
        if (_projeto is not { } projeto || _situacao != SituacaoDoRebase.Editar) return;
        var anterior = (Arquivos.SelectedItem as ArquivoAlterado)?.Caminho;
        var arquivos = await _servicoDiff.ListarLocaisAsync(projeto.Caminho, EscopoDoDiff.Todas, incluirAssinaturas: false);
        var lista = arquivos.EhOk ? arquivos.Valor : [];
        Arquivos.ItemsSource = lista;
        if (lista.Count == 0) LimparDiff(arquivos.EhOk ? Textos.Ler("RebaseCommitSemArquivos") : arquivos.Erro.Causa);
        else Arquivos.SelectedItem = lista.FirstOrDefault(a => a.Caminho == anterior) ?? lista[0];
    }

    async void AoPrincipal(object sender, RoutedEventArgs e)
    {
        if (_projeto is not { } projeto) return;
        switch (_situacao)
        {
            case SituacaoDoRebase.Concluido or SituacaoDoRebase.Abortado:
                Close();
                return;
            case SituacaoDoRebase.Editar:
                if (Monaco.Sujo && !await Monaco.SalvarAsync()) return;
                await ExecutarPassoAsync(c => _execucao.SalvarEdicaoAsync(projeto.Caminho, c));
                return;
            default:
                await ExecutarPassoAsync(c => _execucao.ContinuarAsync(projeto.Caminho, c));
                return;
        }
    }

    async void AoSecundario(object sender, RoutedEventArgs e)
    {
        if (_projeto is { } projeto) await ExecutarPassoAsync(c => _execucao.PularAsync(projeto.Caminho, c));
    }

    async void AoAbortar(object sender, RoutedEventArgs e)
    {
        if (_projeto is not { } projeto) return;
        var confirmou = await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("RebaseAbortarTitulo"), Textos.Ler("RebaseAbortarMensagem"), [])
        { Destrutiva = true });
        if (confirmou) await ExecutarPassoAsync(c => _execucao.AbortarAsync(projeto.Caminho, c));
    }

    async void AoAbrirResolvedor(object sender, RoutedEventArgs e)
    {
        if (_projeto is not { } projeto) return;
        await _conflitos.AbrirAsync(projeto.Caminho, this);
        if (await _execucao.EstadoAsync(projeto.Caminho) is { } estado) await MostrarEstadoAsync(estado);
    }

    async Task ExecutarPassoAsync(Func<CancellationToken, Task<Resultado<EstadoDoRebase>>> passo)
    {
        Ocupar(Principal, true);
        StatusDaExecucao.Text = Textos.Ler("RebaseExecutando");
        var resultado = await passo(CancellationToken.None);
        Ocupar(Principal, false);
        if (!resultado.EhOk)
        {
            StatusDaExecucao.Text = "";
            await _dialogos.MostrarErroAsync(resultado.Erro);
            return;
        }
        await MostrarEstadoAsync(resultado.Valor);
    }

    void Ocupar(UIElement principal, bool ocupado)
    {
        foreach (var botao in new UIElement[] { principal, Secundario, Abortar }) botao.IsEnabled = !ocupado;
        Cursor = ocupado ? System.Windows.Input.Cursors.Wait : null;
    }
}
