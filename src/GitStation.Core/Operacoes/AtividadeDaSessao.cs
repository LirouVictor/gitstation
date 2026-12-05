using GitStation.Core.Saida;

namespace GitStation.Core.Operacoes;

/// <summary>Uma operação em lote terminada, como a lateral (Atividade) e a faixa da Saída a mostram.</summary>
public sealed record RegistroDeAtividade(string Operacao, int Projetos, int Oks, int Avisos, int Erros, bool Interrompido, DateTimeOffset Quando, string TituloNaSaida)
{
    public static RegistroDeAtividade De(IResumoDoLote resumo, DateTimeOffset quando) =>
        new(resumo.Operacao, resumo.Linhas.Count, resumo.Oks, resumo.Avisos, resumo.Erros, resumo.Interrompido, quando, FormatadorDeResumo.Titulo(resumo));

    public SituacaoDaAtividade Situacao => Erros > 0 ? SituacaoDaAtividade.Erro
        : Avisos > 0 || Interrompido ? SituacaoDaAtividade.Aviso : SituacaoDaAtividade.Ok;
}

public enum SituacaoDaAtividade { Ok, Aviso, Erro }

/// <summary>
/// As últimas operações em lote desta sessão, mais recente primeiro. Fica só em memória: o log completo já está na
/// Saída e o histórico de cada repositório, no git. Pode ser avisada de qualquer thread.
/// </summary>
public sealed class AtividadeDaSessao : IDisposable
{
    public const int Maximo = 20;

    readonly object _trava = new();
    readonly List<RegistroDeAtividade> _registros = [];
    readonly DialogosComResumoNaSaida? _dialogos;
    readonly TimeProvider _relogio;

    public AtividadeDaSessao(DialogosComResumoNaSaida? dialogos = null, TimeProvider? relogio = null)
    {
        (_dialogos, _relogio) = (dialogos, relogio ?? TimeProvider.System);
        if (_dialogos is not null) _dialogos.ResumoPronto += Registrar;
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

    public void Registrar(IResumoDoLote resumo)
    {
        var registro = RegistroDeAtividade.De(resumo, _relogio.GetUtcNow());
        lock (_trava)
        {
            _registros.Insert(0, registro);
            if (_registros.Count > Maximo) _registros.RemoveAt(_registros.Count - 1);
        }

        Mudou?.Invoke();
    }

    public void Dispose()
    {
        if (_dialogos is not null) _dialogos.ResumoPronto -= Registrar;
    }
}
