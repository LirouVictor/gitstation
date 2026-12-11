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
    CancellationTokenSource? _pararApos;
    CancellationTokenSource? _abortar;
    Projeto? _projetoAtual;
    DateTime _inicioDoProjetoAtual;
    SaidaDeOperacoes.EscopoDoLote? _logDoLote;

    public bool EmAndamento { get; private set; }

    public string Operacao { get; private set; } = "";

    public bool PararSolicitado => _pararApos?.IsCancellationRequested == true;

    public bool CancelamentoSolicitado => _abortar?.IsCancellationRequested == true;

    /// <summary>Último passo do lote em curso (nulo fora de operação).</summary>
    public EventoDeProgresso? Passo { get; private set; }
    public IReadOnlyList<Projeto> ProjetosDaOperacao { get; private set; } = [];

    public event Action? Alterado;

    /// <summary>Nulo se já havia outra operação em curso. Erro de validação ou cancelamento vai para a Saída e volta no resultado.</summary>
    public async Task<Resultado<ResumoDoLote<TResultado>>?> ExecutarAsync<TOpcoes, TResultado>(
        OperacaoEmLote<TOpcoes, TResultado> operacao, TOpcoes opcoes)
    {
        if (EmAndamento) return null;
        ProjetosDaOperacao = [.. operacao.ProjetosAlvo(opcoes)];
        (EmAndamento, Operacao, Passo, _projetoAtual) = (true, operacao.Nome, null, null);
        _pararApos = new();
        _abortar = new();
        Alterado?.Invoke();
        try
        {
            using var escopo = saida.IniciarEscopoGit();
            _logDoLote = escopo;
            saida.Escrever($"> {operacao.Nome}", TipoDeLinha.Comando);
            var resultado = await executor.ExecutarAsync(operacao, opcoes, new SinaisDoLote(_abortar.Token, _pararApos.Token));
            if (CancelamentoSolicitado) await SoltarTravaDoGitInterrompidoAsync();
            if (resultado.EhOk) return resultado;
            if (resultado.Erro == Erro.Cancelado) saida.Escrever(Mensagens.Ler("Cancelado"), TipoDeLinha.Fraco);
            else saida.Escrever(resultado.Erro.ToString(), TipoDeLinha.Erro);
            return resultado;
        }
        finally
        {
            _logDoLote = null;
            (EmAndamento, Passo, _projetoAtual) = (false, null, null);
            _pararApos.Dispose();
            _abortar.Dispose();
            (_pararApos, _abortar) = (null, null);
            Alterado?.Invoke();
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
        EscreverAvisoDoLote("ParandoAposAtual");
        _pararApos!.Cancel();
        Alterado?.Invoke();
    }

    /// <summary>
    /// Interrompe já o git do projeto atual (o processo é encerrado) e não começa o próximo. O projeto pode ficar pela
    /// metade, como num Ctrl+C no terminal: a grade relê a situação no fim, e a trava que o git deixou é removida.
    /// </summary>
    public void Cancelar()
    {
        if (!EmAndamento || CancelamentoSolicitado) return;
        EscreverAvisoDoLote("CancelandoAtual");
        _pararApos!.Cancel();
        _abortar!.Cancel();
        Alterado?.Invoke();
    }

    void EscreverAvisoDoLote(string chave)
    {
        if (_logDoLote is { } log) log.Escrever(Mensagens.Ler(chave), TipoDeLinha.Aviso);
        else saida.Escrever(Mensagens.Ler(chave), TipoDeLinha.Aviso);
    }

    public void Relatar(EventoDeProgresso evento)
    {
        Passo = evento;
        if (evento.Fase == FaseDoProjeto.Iniciou)
        {
            saida.Escrever($"[{evento.Indice}/{evento.Total}] {evento.Projeto}…", TipoDeLinha.Fraco);
            _projetoAtual = ProjetosDaOperacao.FirstOrDefault(p => p.Nome == evento.Projeto);
            _inicioDoProjetoAtual = DateTime.UtcNow;
        }
        Alterado?.Invoke();
    }

    async Task SoltarTravaDoGitInterrompidoAsync()
    {
        if (_projetoAtual is not { } projeto) return;
        if (await TravaDoGitInterrompido.RemoverAsync(projeto.Caminho, _inicioDoProjetoAtual))
            saida.Escrever(Mensagens.Formatar("TravaDoGitRemovida", projeto.Nome), TipoDeLinha.Fraco);
    }
}
