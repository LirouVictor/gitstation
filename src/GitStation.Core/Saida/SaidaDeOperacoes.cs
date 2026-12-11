namespace GitStation.Core.Saida;

public enum TipoDeLinha { Normal, Titulo, Ok, Aviso, Erro, Comando, Fraco }

public sealed record LinhaDeSaida(DateTime Hora, string Texto, TipoDeLinha Tipo);

/// <summary>
/// Texto da Saída (console). Fica no Core para qualquer operação escrever sem conhecer a tela; a tela só escuta
/// <see cref="Adicionada"/> e <see cref="Limpa"/>. Pode ser usada de qualquer thread.
/// </summary>
public sealed class SaidaDeOperacoes(TimeProvider? relogio = null)
{
    readonly object _trava = new();
    readonly List<LinhaDeSaida> _linhas = [];
    readonly TimeProvider _relogio = relogio ?? TimeProvider.System;
    readonly AsyncLocal<EscopoDoLote?> _escopo = new();
    volatile bool _detalharGit;

    public bool DetalharGit
    {
        get => _detalharGit;
        set => _detalharGit = value;
    }

    internal bool RegistrarComandoGit => _escopo.Value is { Ativo: true };

    internal EscopoDoLote IniciarEscopoGit()
    {
        var escopo = new EscopoDoLote(this, _escopo.Value);
        _escopo.Value = escopo;
        return escopo;
    }

    internal void AoConcluirLote(Action<IReadOnlyList<LinhaDeSaida>> publicar, IReadOnlyList<LinhaDeSaida> resumo)
    {
        if (_escopo.Value is { Ativo: true } escopo) escopo.AoConcluir(publicar);
        else publicar([.. resumo.Select(Sanitizar)]);
    }

    internal sealed class EscopoDoLote(SaidaDeOperacoes saida, EscopoDoLote? anterior) : IDisposable
    {
        readonly List<LinhaDeSaida> _log = [];
        Action<IReadOnlyList<LinhaDeSaida>>? _publicar;
        volatile bool _encerrado;

        internal bool Ativo => !_encerrado;

        // Chamado sob a mesma trava usada para ordenar as linhas da Saída.
        internal void Registrar(LinhaDeSaida linha)
        {
            if (!_encerrado) _log.Add(Sanitizar(linha));
        }

        internal void AoConcluir(Action<IReadOnlyList<LinhaDeSaida>> publicar)
        {
            lock (saida._trava) _publicar += publicar;
        }

        internal void Escrever(string texto, TipoDeLinha tipo) => saida.Escrever(texto, tipo, this, mostrar: true);

        public void Dispose()
        {
            saida._escopo.Value = anterior;
            Action<IReadOnlyList<LinhaDeSaida>>? publicar;
            LinhaDeSaida[] log;
            lock (saida._trava)
            {
                if (_encerrado) return;
                _encerrado = true;
                publicar = _publicar;
                _publicar = null;
                log = publicar is null ? [] : [.. _log];
                _log.Clear();
            }
            publicar?.Invoke(log);
        }
    }

    static LinhaDeSaida Sanitizar(LinhaDeSaida linha)
    {
        var texto = DetalhesDoGit.OcultarCredenciais(linha.Texto);
        return texto == linha.Texto ? linha : linha with { Texto = texto };
    }

    public event Action<LinhaDeSaida>? Adicionada;

    public event Action? Limpa;

    public IReadOnlyList<LinhaDeSaida> Linhas
    {
        get { lock (_trava) return [.. _linhas]; }
    }

    public void Escrever(string texto, TipoDeLinha tipo = TipoDeLinha.Normal) =>
        Escrever(texto, tipo, _escopo.Value, mostrar: true);

    internal void EscreverDetalheGit(string texto, TipoDeLinha tipo) =>
        Escrever(texto, tipo, _escopo.Value, mostrar: DetalharGit);

    void Escrever(string texto, TipoDeLinha tipo, EscopoDoLote? escopo, bool mostrar)
    {
        foreach (var parte in texto.Replace("\r\n", "\n").Split('\n'))
        {
            var linha = new LinhaDeSaida(_relogio.GetLocalNow().DateTime, parte, tipo);
            lock (_trava)
            {
                if (mostrar) _linhas.Add(linha);
                escopo?.Registrar(linha);
            }
            if (mostrar) Adicionada?.Invoke(linha);
        }
    }

    public void Limpar()
    {
        lock (_trava) _linhas.Clear();
        Limpa?.Invoke();
    }

    public string Texto() => string.Join(Environment.NewLine, Linhas.Select(l => l.Texto));
}
