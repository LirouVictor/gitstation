using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;

namespace GitStation.Core.Operacoes;

/// <summary>
/// Roda uma operação por vez para a tela: sinais de cancelamento ("Parar após o projeto atual" e "Cancelar agora"),
/// progresso e o texto da Saída. É também o <see cref="IProgresso"/> que as operações recebem.
/// </summary>
public sealed class CoordenadorDeOperacoes(IExecutorDeOperacoes executor, SaidaDeOperacoes saida) : IProgresso, IDisposable
{
    // Relatar chega de várias threads no lote em paralelo.
    readonly object _trava = new();
    readonly Dictionary<int, ProjetoEmCurso> _emCurso = [];
    readonly List<ProjetoEmCurso> _interrompidos = [];
    CancellationTokenSource? _pararApos;
    CancellationTokenSource? _abortar;
    SaidaDeOperacoes.EscopoDoLote? _logDoLote;
    SynchronizationContext? _tela;
    int _concluidos;

    sealed record ProjetoEmCurso(Projeto? Projeto, DateTime InicioUtc);

    public bool EmAndamento { get; private set; }

    public string Operacao { get; private set; } = "";

    public bool PararSolicitado => _pararApos?.IsCancellationRequested == true;

    public bool CancelamentoSolicitado => _abortar?.IsCancellationRequested == true;

    /// <summary>Último passo do lote em curso (nulo fora de operação).</summary>
    public EventoDeProgresso? Passo { get; private set; }
    public IReadOnlyList<Projeto> ProjetosDaOperacao { get; private set; } = [];

    /// <summary>A operação em curso roda vários projetos ao mesmo tempo.</summary>
    public bool Paralelo { get; private set; }

    /// <summary>Projetos que já terminaram no lote em curso.</summary>
    public int Concluidos
    {
        get { lock (_trava) return _concluidos; }
    }

    /// <summary>Nomes dos projetos rodando agora, na ordem do lote.</summary>
    public IReadOnlyList<string> EmCurso
    {
        get { lock (_trava) return [.. _emCurso.OrderBy(p => p.Key).Select(p => p.Value.Projeto?.Nome ?? "")]; }
    }

    public event Action? Alterado;

    /// <summary>Nulo se já havia outra operação em curso. Erro de validação ou cancelamento vai para a Saída e volta no resultado.</summary>
    public async Task<Resultado<ResumoDoLote<TResultado>>?> ExecutarAsync<TOpcoes, TResultado>(
        OperacaoEmLote<TOpcoes, TResultado> operacao, TOpcoes opcoes)
    {
        if (EmAndamento) return null;
        _tela = SynchronizationContext.Current;
        ProjetosDaOperacao = [.. operacao.ProjetosAlvo(opcoes)];
        (EmAndamento, Operacao, Passo, Paralelo) = (true, operacao.Nome, null, operacao.Paralelismo > 1 && ProjetosDaOperacao.Count > 1);
        LimparProjetos();
        _pararApos = new();
        _abortar = new();
        Avisar();
        try
        {
            using var escopo = saida.IniciarEscopoGit();
            _logDoLote = escopo;
            saida.Escrever($"> {operacao.Nome}", TipoDeLinha.Comando);
            var resultado = await executor.ExecutarAsync(operacao, opcoes, new SinaisDoLote(_abortar.Token, _pararApos.Token));
            if (CancelamentoSolicitado) await SoltarTravasDoGitInterrompidoAsync();
            if (resultado.EhOk) return resultado;
            if (resultado.Erro == Erro.Cancelado) saida.Escrever(Mensagens.Ler("Cancelado"), TipoDeLinha.Fraco);
            else saida.Escrever(resultado.Erro.ToString(), TipoDeLinha.Erro);
            return resultado;
        }
        finally
        {
            _logDoLote = null;
            (EmAndamento, Passo, Paralelo) = (false, null, false);
            LimparProjetos();
            _pararApos.Dispose();
            _abortar.Dispose();
            (_pararApos, _abortar) = (null, null);
            Avisar();
        }
    }

    public void Dispose()
    {
        _pararApos?.Dispose();
        _abortar?.Dispose();
    }

    /// <summary>Deixa o projeto atual terminar e não começa o próximo.</summary>
    public void PararApos()
    {
        if (!EmAndamento || PararSolicitado) return;
        EscreverAvisoDoLote(Paralelo ? "ParandoAposEmAndamento" : "ParandoAposAtual");
        _pararApos!.Cancel();
        Avisar();
    }

    /// <summary>
    /// Interrompe já o git do projeto atual (o processo é encerrado) e não começa o próximo. O projeto pode ficar pela
    /// metade, como num Ctrl+C no terminal: a grade relê a situação no fim, e a trava que o git deixou é removida.
    /// </summary>
    public void Cancelar()
    {
        if (!EmAndamento || CancelamentoSolicitado) return;
        EscreverAvisoDoLote(Paralelo ? "CancelandoEmAndamento" : "CancelandoAtual");
        _pararApos!.Cancel();
        _abortar!.Cancel();
        // Depois do Cancel: quem começar a partir daqui entra em _interrompidos pelo Relatar (mesma trava).
        lock (_trava) _interrompidos.AddRange(_emCurso.Values);
        Avisar();
    }

    void EscreverAvisoDoLote(string chave)
    {
        if (_logDoLote is { } log) log.Escrever(Mensagens.Ler(chave), TipoDeLinha.Aviso);
        else saida.Escrever(Mensagens.Ler(chave), TipoDeLinha.Aviso);
    }

    public void Relatar(EventoDeProgresso evento)
    {
        var iniciou = evento.Fase == FaseDoProjeto.Iniciou;
        lock (_trava)
        {
            Passo = evento;
            if (iniciou)
            {
                var emCurso = new ProjetoEmCurso(ProjetosDaOperacao.FirstOrDefault(p => p.Nome == evento.Projeto), DateTime.UtcNow);
                _emCurso[evento.Indice] = emCurso;
                // Começou depois do Cancelar (já passava da checagem): o git dele também é encerrado.
                if (CancelamentoSolicitado) _interrompidos.Add(emCurso);
            }
            else if (_emCurso.Remove(evento.Indice))
            {
                _concluidos++;
            }
        }

        if (iniciou) saida.Escrever($"[{evento.Indice}/{evento.Total}] {evento.Projeto}…", TipoDeLinha.Fraco);
        else if (Paralelo && evento.Situacao is { } situacao)
            saida.Escrever(FormatadorDeResumo.Linha(evento.Projeto, situacao, evento.Mensagem ?? ""), FormatadorDeResumo.Tipo(situacao));
        Avisar();
    }

    // No lote em paralelo o progresso chega das threads dos projetos; quem escuta (barra de ações, barra de status)
    // mexe em objetos da tela e conta com o aviso na thread que começou a operação.
    void Avisar()
    {
        if (_tela is null || SynchronizationContext.Current == _tela) Alterado?.Invoke();
        else _tela.Post(_ => Alterado?.Invoke(), null);
    }

    public IDisposable? AgruparProjeto(string projeto) => Paralelo ? saida.AgruparProjeto() : null;

    void LimparProjetos()
    {
        lock (_trava)
        {
            _emCurso.Clear();
            _interrompidos.Clear();
            _concluidos = 0;
        }
    }

    // Cada projeto que rodava quando o Cancelar encerrou o git pode ter deixado um index.lock.
    async Task SoltarTravasDoGitInterrompidoAsync()
    {
        ProjetoEmCurso[] interrompidos;
        lock (_trava) interrompidos = [.. _interrompidos.Where(p => p.Projeto is not null).Distinct()];
        var removidas = await Task.WhenAll(interrompidos.Select(async p =>
            await TravaDoGitInterrompido.RemoverAsync(p.Projeto!.Caminho, p.InicioUtc) ? p.Projeto.Nome : null));
        foreach (var nome in removidas.OfType<string>())
            saida.Escrever(Mensagens.Formatar("TravaDoGitRemovida", nome), TipoDeLinha.Fraco);
    }
}
