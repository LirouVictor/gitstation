using GitStation.Core.Armazenamento;
using GitStation.Core.Saida;

namespace GitStation.Core.Operacoes;

/// <summary>Uma operação em lote terminada, como a lateral (Atividade) e a faixa da Saída a mostram.</summary>
public sealed record RegistroDeAtividade(string Operacao, int Projetos, int Oks, int Avisos, int Erros, bool Interrompido, DateTimeOffset Quando, string TituloNaSaida)
{
    public IReadOnlyList<LinhaDoResumo> Linhas { get; init; } = [];
    public IReadOnlyList<LinhaDoResumo> NaoExecutadas { get; init; } = [];
    public IReadOnlyList<string> CaminhosParaRetomar { get; init; } = [];
    public IReadOnlyList<LinhaDeSaida> Log { get; init; } = [];

    public static RegistroDeAtividade De(IResumoDoLote resumo, DateTimeOffset quando) =>
        new(resumo.Operacao, resumo.Linhas.Count, resumo.Oks, resumo.Avisos, resumo.Erros, resumo.Interrompido, quando, FormatadorDeResumo.Titulo(resumo))
        {
            Linhas = resumo.Linhas,
            NaoExecutadas = resumo.LinhasNaoExecutadas,
            CaminhosParaRetomar = resumo.CaminhosParaRetomar,
        };

    public SituacaoDaAtividade Situacao => Erros > 0 ? SituacaoDaAtividade.Erro
        : Avisos > 0 || Interrompido ? SituacaoDaAtividade.Aviso : SituacaoDaAtividade.Ok;
}

public enum SituacaoDaAtividade { Ok, Aviso, Erro }

/// <summary>
/// Operações em lote da sessão e histórico local de resumos. Pode receber notificações de qualquer thread.
/// </summary>
public sealed class AtividadeDaSessao : IDisposable
{
    public const int Maximo = 20;

    readonly object _trava = new();
    readonly List<RegistroDeAtividade> _registros = [];
    readonly List<RegistroDeAtividade> _historico = [];
    readonly IArmazenamento<RegistroDeAtividade[]>? _arquivo;
    readonly DialogosComResumoNaSaida? _dialogos;
    readonly TimeProvider _relogio;

    public AtividadeDaSessao(DialogosComResumoNaSaida? dialogos = null, TimeProvider? relogio = null,
        IArmazenamento<RegistroDeAtividade[]>? arquivo = null)
    {
        (_dialogos, _relogio) = (dialogos, relogio ?? TimeProvider.System);
        _arquivo = arquivo;
        if (arquivo?.Carregar() is { EhOk: true } lidos) _historico.AddRange(lidos.Valor.Take(Maximo));
        if (_dialogos is not null) _dialogos.ResumoComLogPronto += Registrar;
    }

    public event Action? Mudou;

    public IReadOnlyList<RegistroDeAtividade> Recentes
    {
        get { lock (_trava) return [.. _registros]; }
    }

    public RegistroDeAtividade? Ultimo
    {
        get { lock (_trava) return _registros.Count > 0 ? _registros[0] : null; }
    }

    public IReadOnlyList<RegistroDeAtividade> Historico
    {
        get { lock (_trava) return [.. _historico]; }
    }

    public void Registrar(IResumoDoLote resumo, IReadOnlyList<LinhaDeSaida>? log = null)
    {
        var registro = RegistroDeAtividade.De(resumo, _relogio.GetUtcNow()) with { Log = log ?? [] };
        lock (_trava)
        {
            _registros.Insert(0, registro);
            if (_registros.Count > Maximo) _registros.RemoveAt(_registros.Count - 1);
            _historico.Insert(0, registro);
            if (_historico.Count > Maximo) _historico.RemoveAt(_historico.Count - 1);
            _arquivo?.Salvar([.. _historico]);
        }

        Mudou?.Invoke();
    }

    /// <summary>Ainda tem projetos para "Marcar para retomar": por padrão, "Limpar" mantém a operação.</summary>
    public static bool TemParaRetomar(RegistroDeAtividade registro) => registro.CaminhosParaRetomar.Count > 0;

    /// <summary>
    /// Quantas operações "Limpar" remove por padrão e quantas ficam por terem o que retomar. A lista nunca tem lote em andamento:
    /// ele só entra ao terminar.
    /// </summary>
    public (int Removiveis, int ParaRetomar) ContarParaLimpar()
    {
        lock (_trava)
        {
            var paraRetomar = _historico.Count(TemParaRetomar);
            return (_historico.Count - paraRetomar, paraRetomar);
        }
    }

    /// <summary>
    /// Remove do histórico (e do arquivo) e da sessão as operações sem nada para retomar; com <paramref name="incluirParaRetomar"/>,
    /// remove todas (um lote que falha sempre não pode travar a limpeza). Devolve quantas saíram do histórico.
    /// </summary>
    public int Limpar(bool incluirParaRetomar = false)
    {
        bool Sai(RegistroDeAtividade r) => incluirParaRetomar || !TemParaRetomar(r);
        int removidas;
        lock (_trava)
        {
            removidas = _historico.RemoveAll(Sai);
            var removidasDaSessao = _registros.RemoveAll(Sai);
            if (removidas == 0 && removidasDaSessao == 0) return 0;
            _arquivo?.Salvar([.. _historico]);
        }

        Mudou?.Invoke();
        return removidas;
    }

    public void Dispose()
    {
        if (_dialogos is not null) _dialogos.ResumoComLogPronto -= Registrar;
    }
}
