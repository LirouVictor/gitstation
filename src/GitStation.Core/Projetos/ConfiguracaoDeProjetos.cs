namespace GitStation.Core.Projetos;

public interface IModoBeta
{
    bool Ligado { get; }
}

public sealed class ModoBetaFixo(bool ligado = false) : IModoBeta
{
    public bool Ligado { get; } = ligado;
}

/// <summary>Catálogo em uso e os projetos que ele resolve.</summary>
public interface IConfiguracaoDeProjetos : IModoBeta
{
    CatalogoDeProjetos Catalogo { get; }

    IReadOnlyList<Projeto> Projetos { get; }

    /// <summary>Worktrees vinculadas dos projetos, lidas do registro do git (ver <see cref="ResolvedorDeProjetos.SepararWorktrees"/>).</summary>
    IReadOnlyList<Projeto> Worktrees => [];

    /// <summary>Relê só as worktrees (sem processo git), para as criadas ou removidas fora do app; avisa <see cref="Alterado"/> se mudaram.</summary>
    void ReleWorktrees() { }

    /// <summary>
    /// Como <see cref="ReleWorktrees"/>, com a leitura dos arquivos fora da thread de quem chama e a publicação (e o
    /// <see cref="Alterado"/>) de volta nela. Chame da UI. Não publica se foi cancelada ou se outra releitura, um
    /// <see cref="Salvar"/> ou um <see cref="SalvarRaiz"/> começou depois dela.
    /// </summary>
    Task ReleWorktreesAsync(CancellationToken cancelar = default)
    {
        cancelar.ThrowIfCancellationRequested();
        ReleWorktrees();
        return Task.CompletedTask;
    }

    /// <summary>Texto para o usuário quando a configuração foi recuperada ou algo não pôde ser lido; vazio se está tudo bem.</summary>
    string Aviso { get; }

    Resultado<Nada> Salvar(CatalogoDeProjetos catalogo);

    Resultado<Nada> SalvarModoBeta(bool ligado);

    /// <summary>
    /// Troca a pasta raiz (vazia tira a raiz). Dos repositórios <paramref name="encontrados"/> nela, os que não estão em
    /// <paramref name="mostrados"/> vão para os ocultos.
    /// </summary>
    Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados);

    event EventHandler? Alterado;
}

/// <summary>
/// Grava em <c>projetos.json</c> e guarda a versão anterior em <c>projetos-backup.json</c>. Arquivo inválido gera aviso e usa o
/// backup, sem sobrescrever o original.
/// </summary>
public sealed class ConfiguracaoDeProjetos : IConfiguracaoDeProjetos
{
    readonly Armazenamento<CatalogoDeProjetos> _principal;
    readonly Armazenamento<CatalogoDeProjetos> _backup;
    readonly Func<CatalogoDeProjetos> _padrao;

    // Muda a cada releitura de worktrees e a cada Aplicar: a leitura superada por outra mais nova ou por uma configuração nova
    // não publica.
    int _geracao;

    public ConfiguracaoDeProjetos(PastaDeDados pasta, Func<CatalogoDeProjetos>? padrao = null)
    {
        _padrao = padrao ?? CatalogoDeProjetos.Padrao;
        _principal = new(pasta, "projetos", padrao: _padrao);
        _backup = new(pasta, "projetos-backup");
        Carregar();
    }

    public event EventHandler? Alterado;

    public CatalogoDeProjetos Catalogo { get; private set; } = new();

    public IReadOnlyList<Projeto> Projetos { get; private set; } = [];

    public IReadOnlyList<Projeto> Worktrees { get; private set; } = [];

    public void ReleWorktrees() => Publicar(++_geracao, ResolvedorDeProjetos.WorktreesDe(Principais()));

    public async Task ReleWorktreesAsync(CancellationToken cancelar = default)
    {
        var geracao = ++_geracao;
        var principais = Principais();
        var atuais = await Task.Run(() => ResolvedorDeProjetos.WorktreesDe(principais), cancelar);
        cancelar.ThrowIfCancellationRequested();
        Publicar(geracao, atuais);
    }

    Projeto[] Principais() => [.. Projetos.Where(p => !p.EhWorktree)];

    void Publicar(int geracao, IReadOnlyList<Projeto> atuais)
    {
        if (geracao != _geracao || atuais.SequenceEqual(Worktrees)) return;
        Worktrees = atuais;
        Alterado?.Invoke(this, EventArgs.Empty);
    }

    public string Aviso { get; private set; } = "";

    public bool Ligado => Catalogo.ModoBeta;

    public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo)
    {
        if (catalogo.Validar() is { } invalido) return Resultado.Falha<Nada>(invalido);

        if (File.Exists(_principal.Arquivo) && _principal.Carregar() is { EhOk: true } atual) _backup.Salvar(atual.Valor);
        var gravou = _principal.Salvar(catalogo);
        if (!gravou.EhOk) return gravou;

        Aviso = "";
        Aplicar(catalogo);
        Alterado?.Invoke(this, EventArgs.Empty);
        return gravou;
    }

    public Resultado<Nada> SalvarModoBeta(bool ligado) => Salvar(Catalogo with { ModoBeta = ligado });

    public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados)
    {
        var catalogo = string.IsNullOrWhiteSpace(raiz) ? Catalogo with { Raiz = "" } : DescobertaDeProjetos.Redescobrir(Catalogo, raiz);
        return Salvar(catalogo.ComOcultos(encontrados, mostrados));
    }

    void Carregar()
    {
        var existia = File.Exists(_principal.Arquivo);
        var lido = _principal.Carregar();
        var problema = lido.EhOk ? lido.Valor.Validar() : lido.Erro;
        var catalogo = problema is null ? lido.Valor : Recuperar(problema);
        var migrado = problema is null ? MigracaoDasFamilias.Migrar(catalogo) : catalogo;
        var principaisAntes = catalogo.Principais;

        Aplicar(migrado);

        // Em recuperação nada é gravado sozinho: o original inválido fica para o usuário corrigir.
        if (problema is null && !ReferenceEquals(migrado, catalogo) && existia) _backup.Salvar(catalogo);
        if (problema is null && (!existia || !ReferenceEquals(migrado, catalogo) || MudouPrincipais(principaisAntes))) _principal.Salvar(Catalogo);
    }

    CatalogoDeProjetos Recuperar(Erro problema)
    {
        Aviso = Mensagens.Formatar("ProjetosConfigInvalida", problema);
        var backup = _backup.Carregar();
        return backup.EhOk && backup.Valor.Validar() is null ? backup.Valor : _padrao();
    }

    void Aplicar(CatalogoDeProjetos catalogo)
    {
        var resolvidos = ResolvedorDeProjetos.Resolver(catalogo);
        _geracao++;
        Catalogo = catalogo with { Principais = new Dictionary<string, string>(resolvidos.Principais) };
        Projetos = resolvidos.Projetos;
        Worktrees = resolvidos.Worktrees;
        if (resolvidos.Avisos.Count > 0) Aviso = string.Join('\n', new[] { Aviso }.Concat(resolvidos.Avisos).Where(a => a.Length > 0));
    }

    bool MudouPrincipais(IReadOnlyDictionary<string, string> antes) =>
        antes.Count != Catalogo.Principais.Count || antes.Any(p => !Catalogo.Principais.TryGetValue(p.Key, out var v) || v != p.Value);
}
