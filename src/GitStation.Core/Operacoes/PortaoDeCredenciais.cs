namespace GitStation.Core.Operacoes;

/// <summary>
/// No lote em paralelo, impede que dois projetos peçam credencial ao mesmo tempo (janela do Git Credential Manager,
/// askpass, senha da chave SSH, confirmação de chave de host). Quem vai falar com um servidor ainda não liberado passa
/// sozinho por <see cref="EntrarAsync"/>; quando um projeto daquele servidor termina sem erro, a credencial está no
/// cofre e o servidor fica liberado: os demais projetos dele rodam juntos sem passar por aqui. Se falhou (senha
/// cancelada, por exemplo), o próximo do mesmo servidor tenta, também sozinho. Projetos sem servidor (remoto local)
/// nunca esperam.
/// </summary>
internal sealed class PortaoDeCredenciais : IDisposable
{
    readonly SemaphoreSlim _vez = new(1, 1);
    readonly HashSet<string> _liberados = new(StringComparer.OrdinalIgnoreCase);
    readonly object _trava = new();

    /// <summary>Lança <see cref="OperationCanceledException"/> se cancelado enquanto espera a vez.</summary>
    public async Task<Passagem> EntrarAsync(IReadOnlyCollection<string> servidores, CancellationToken cancelar)
    {
        if (Liberados(servidores)) return Passagem.Livre;
        await _vez.WaitAsync(cancelar);
        if (!Liberados(servidores)) return new Passagem(this, servidores);
        _vez.Release();
        return Passagem.Livre;
    }

    public void Dispose() => _vez.Dispose();

    bool Liberados(IReadOnlyCollection<string> servidores)
    {
        lock (_trava) return servidores.All(_liberados.Contains);
    }

    void Sair(IReadOnlyCollection<string> servidores, bool deuCerto)
    {
        if (deuCerto)
        {
            lock (_trava) _liberados.UnionWith(servidores);
        }
        _vez.Release();
    }

    /// <summary>A vez de um projeto. <see cref="Dispose"/> sem <see cref="Concluir"/> conta como falha (o servidor segue fechado).</summary>
    public sealed class Passagem : IDisposable
    {
        readonly PortaoDeCredenciais? _portao;
        readonly IReadOnlyCollection<string> _servidores;
        bool _deuCerto;
        int _saiu;

        internal static readonly Passagem Livre = new(null, []);

        internal Passagem(PortaoDeCredenciais? portao, IReadOnlyCollection<string> servidores) =>
            (_portao, _servidores) = (portao, servidores);

        /// <summary>Exclusiva: este projeto é o único que pode pedir credencial agora.</summary>
        public bool Exclusiva => _portao is not null;

        public void Concluir(bool deuCerto) => _deuCerto = deuCerto;

        public void Dispose()
        {
            if (_portao is not null && Interlocked.Exchange(ref _saiu, 1) == 0) _portao.Sair(_servidores, _deuCerto);
        }
    }
}
