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
    readonly AsyncLocal<BlocoDoProjeto?> _bloco = new();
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

    /// <summary>Lote em paralelo: as linhas deste fluxo vão para o log do lote juntas, quando o bloco fecha.</summary>
    internal IDisposable? AgruparProjeto()
    {
        if (_escopo.Value is not { Ativo: true } escopo) return null;
        var bloco = new BlocoDoProjeto(this, escopo, _bloco.Value);
        _bloco.Value = bloco;
        return bloco;
    }

    internal sealed class BlocoDoProjeto(SaidaDeOperacoes saida, EscopoDoLote escopo, BlocoDoProjeto? anterior) : IDisposable
    {
        readonly List<LinhaDeSaida> _linhas = [];
        bool _fechado;

        internal EscopoDoLote Escopo => escopo;

        // Chamado sob a trava da Saída.
        internal void Registrar(LinhaDeSaida linha)
        {
            if (_fechado) escopo.Registrar(linha);
            else _linhas.Add(linha);
        }

        public void Dispose()
        {
            saida._bloco.Value = anterior;
            lock (saida._trava)
            {
                if (_fechado) return;
                _fechado = true;
                foreach (var linha in _linhas) escopo.Registrar(linha);
                _linhas.Clear();
            }
        }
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

    // Um texto de várias linhas entra inteiro, sem linha de outro projeto no meio (lote em paralelo). O aviso de
    // Adicionada sai dentro da trava para a tela receber as linhas na mesma ordem da lista; quem escuta só enfileira.
    void Escrever(string texto, TipoDeLinha tipo, EscopoDoLote? escopo, bool mostrar)
    {
        var hora = _relogio.GetLocalNow().DateTime;
        var bloco = _bloco.Value is { } b && ReferenceEquals(b.Escopo, escopo) ? b : null;
        lock (_trava)
        {
            foreach (var parte in texto.Replace("\r\n", "\n").Split('\n'))
            {
                var linha = new LinhaDeSaida(hora, parte, tipo);
                if (mostrar) _linhas.Add(linha);
                if (bloco is not null) bloco.Registrar(linha);
                else escopo?.Registrar(linha);
                if (mostrar) Adicionada?.Invoke(linha);
            }
        }
    }

    public void Limpar()
    {
        lock (_trava) _linhas.Clear();
        Limpa?.Invoke();
    }

    public string Texto() => string.Join(Environment.NewLine, Linhas.Select(l => l.Texto));
}
