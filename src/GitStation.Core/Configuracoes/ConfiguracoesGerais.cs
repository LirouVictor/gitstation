using GitStation.Core.Armazenamento;

namespace GitStation.Core.Configuracoes;

public static class FerramentasDeDiff
{
    public const string Interno = "interno";
    public const string Tortoise = "tortoise";
    public const string Personalizada = "personalizada";
    public const string WinMerge = "winmerge";

    public static IReadOnlyList<string> Todas { get; } = [Interno, Tortoise, WinMerge, Personalizada];

    public static string Nome(string id) => id switch
    {
        Tortoise => "TortoiseGit",
        WinMerge => "WinMerge",
        Personalizada => Mensagens.Ler("DiffPersonalizado"),
        _ => Mensagens.Ler("DiffInterno"),
    };

    /// <summary>Valor desconhecido ou vazio vira o interno.</summary>
    public static string Normalizar(string? id)
    {
        var limpo = (id ?? "").Trim().ToLowerInvariant();
        return Todas.Contains(limpo) ? limpo : Interno;
    }
}

public enum ClienteSsh { DoGit, OpenSsh, Plink }

public sealed record ConfigDeSsh
{
    public ClienteSsh Cliente { get; init; }
    public string ExecutavelPlink { get; init; } = "";
    public string ChavePpk { get; init; } = "";
}

/// <summary>
/// Um alinhamento: ao trocar um dos projetos de origem, o destino vai para a tag com a versão lida no XML.
/// Ex.: as origens web alinham o grupo Framework-Web; a origem do app alinha o grupo dos frameworks do app.
/// </summary>
public sealed record AlinhamentoDeGrupo
{
    public string Nome { get; init; } = "";
    public IReadOnlyList<string> Origens { get; init; } = [];
    public string ArquivoXml { get; init; } = "pom.xml";
    public string Propriedade { get; init; } = "properties/version";
    public string GrupoDestino { get; init; } = "";
    public string ProjetoDestino { get; init; } = "";

    /// <summary>Nome para mensagens: o informado ou, sem ele, o nome do destino.</summary>
    public string Rotulo => Nome.Trim() is { Length: > 0 } nome ? nome
        : string.IsNullOrWhiteSpace(ProjetoDestino) ? GrupoDestino : Path.GetFileName(ProjetoDestino);

    public bool TemOrigem(string projeto) => Origens.Contains(projeto, StringComparer.OrdinalIgnoreCase);

    public Erro? Validar()
    {
        var regra = Rotulo.Length > 0 ? Mensagens.Formatar("RegraRotulo", Rotulo) : "";
        var temGrupo = !string.IsNullOrWhiteSpace(GrupoDestino);
        var temProjeto = !string.IsNullOrWhiteSpace(ProjetoDestino);
        if (Origens.Count == 0 || temGrupo == temProjeto)
            return new Erro(Mensagens.Formatar("RegraOrigemEDestino", regra));
        if (temProjeto && !Path.IsPathFullyQualified(ProjetoDestino))
            return new Erro(Mensagens.Formatar("RegraProjetoDoCatalogo", regra));
        if (string.IsNullOrWhiteSpace(ArquivoXml) || Path.IsPathRooted(ArquivoXml)
            || ArquivoXml.Split('/', '\\').Any(p => p is ".." or "." or ""))
            return new Erro(Mensagens.Formatar("RegraCaminhoDoXml", regra));
        if (Propriedade.Split('/').Any(string.IsNullOrWhiteSpace))
            return new Erro(Mensagens.Formatar("RegraPropriedadeDoXml", regra));
        return null;
    }
}

/// <summary>
/// Regras de checkout: um interruptor geral e um ou mais alinhamentos. Configurações antigas tinham um alinhamento só
/// direto aqui (<see cref="Origens"/>, <see cref="GrupoDestino"/>...); elas continuam valendo como o primeiro da lista.
/// </summary>
public sealed record RegraDeCheckout
{
    public bool Ligada { get; init; }

    public IReadOnlyList<AlinhamentoDeGrupo>? Alinhamentos { get; init; }

    // Formato antigo, de um alinhamento só. Lido de configurações salvas antes da lista; ao salvar de novo, vai vazio.
    public IReadOnlyList<string> Origens { get; init; } = [];
    public string ArquivoXml { get; init; } = "pom.xml";
    public string Propriedade { get; init; } = "properties/version";
    public string GrupoDestino { get; init; } = "";

    /// <summary>Os alinhamentos em vigor: a lista nova ou, numa configuração antiga, o alinhamento único.</summary>
    public IReadOnlyList<AlinhamentoDeGrupo> Todos => Alinhamentos is { Count: > 0 } lista ? lista
        : Origens.Count > 0 || GrupoDestino.Length > 0
            ? [new AlinhamentoDeGrupo { Origens = Origens, ArquivoXml = ArquivoXml, Propriedade = Propriedade, GrupoDestino = GrupoDestino }]
            : [];

    /// <summary>O alinhamento que o checkout deste projeto dispara, se houver.</summary>
    public AlinhamentoDeGrupo? DaOrigem(string projeto) => Todos.FirstOrDefault(a => a.TemOrigem(projeto));

    public bool UsaGrupo(string grupo) => Todos.Any(a => string.Equals(a.GrupoDestino, grupo, StringComparison.OrdinalIgnoreCase));

    /// <summary>Só a lista nova, sem os campos do formato antigo: é o que se grava.</summary>
    public static RegraDeCheckout Com(bool ligada, IReadOnlyList<AlinhamentoDeGrupo> alinhamentos) =>
        new() { Ligada = ligada, Alinhamentos = alinhamentos, Origens = [], GrupoDestino = "" };

    public Erro? Validar()
    {
        if (!Ligada) return null;
        var todos = Todos;
        if (todos.Count == 0) return new Erro(Mensagens.Ler("RegraAoMenosUma"));
        foreach (var alinhamento in todos)
            if (alinhamento.Validar() is { } erro) return erro;
        var repetida = todos.SelectMany(a => a.Origens.Select(o => (Origem: o, Regra: a.Rotulo)))
            .GroupBy(x => x.Origem, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        return repetida is null ? null
            : new Erro(Mensagens.Formatar("RegraOrigemRepetida", repetida.Key, string.Join(", ", repetida.Select(x => x.Regra))),
                null, Mensagens.Ler("RegraUmaPorOrigem"));
    }
}

public sealed record ConfigDeGit
{
    public string FerramentaDeDiff { get; init; } = FerramentasDeDiff.Interno;

    /// <summary>Intervalo do fetch automático, de 1 a 240 minutos. Ligar e desligar fica na janela principal.</summary>
    public int FetchMinutos { get; init; } = 10;

    /// <summary>Última escolha da caixa "tags" do Fetch manual.</summary>
    public bool FetchComTags { get; init; }

    /// <summary>
    /// GPU dentro do processo do navegador do WebView2 (editores de código): um processo e ~40–75 MiB a menos. Desligada
    /// por padrão, também em arquivo antigo sem o campo: é uma flag do navegador, que a Microsoft não garante entre
    /// versões do runtime, e uma falha da GPU derruba o navegador de todas as janelas abertas.
    /// </summary>
    public bool EditorGpuNoNavegador { get; init; }

    /// <summary>Pasta sugerida para uma worktree nova: <c>{pai}</c>, <c>{repo}</c> e <c>{branch}</c> (ver <c>CriacaoDeWorktree.SugerirPasta</c>).</summary>
    public string PastaDasWorktrees { get; init; } = "{pai}\\{repo}.worktrees\\{branch}";
}

public sealed record ConfigDeCaminhos
{

    public string ExecutavelDiff { get; init; } = "";
    public string ArgumentosDiff { get; init; } = "";
    public string ArgumentosConflito { get; init; } = "";

    public string WinMerge { get; init; } = "";

    /// <summary>Pasta bin do TortoiseGit; vazio = procurar nos lugares de costume.</summary>
    public string TortoiseGit { get; init; } = "";

    /// <summary>Executável do editor que abre as worktrees; vazio = o VS Code, se estiver instalado.</summary>
    public string Editor { get; init; } = "";

    /// <summary>Argumentos do editor, com <c>{pasta}</c> no lugar da pasta (ver <see cref="Worktrees.EditorDaPasta"/>).</summary>
    public string ArgumentosDoEditor { get; init; } = Worktrees.EditorDaPasta.PadraoDosArgumentos;
}

/// <summary>Conteúdo de <c>configuracoes.json</c>. Raiz dos projetos e proteção de branches têm arquivo próprio.</summary>
public sealed record ConfiguracoesGerais
{
    public ConfigDeGit Git { get; init; } = new();

    public ConfigDeCaminhos Caminhos { get; init; } = new();

    public ConfigDeSsh Ssh { get; init; } = new();

    public RegraDeCheckout RegraDeCheckout { get; init; } = new();

    /// <summary>Nulo se pode gravar; senão, o motivo.</summary>
    public Erro? Validar()
    {
        if (Git.FetchMinutos is < 1 or > 240) return new Erro(Mensagens.Ler("FetchIntervaloInvalido"), Mensagens.Formatar("FetchMinutos", Git.FetchMinutos), Mensagens.Ler("FetchUseDe1A240"));
        if (!FerramentasDeDiff.Todas.Contains(Git.FerramentaDeDiff)) return new Erro(Mensagens.Ler("DiffFerramentaDesconhecida"), Git.FerramentaDeDiff);
        if (Ssh.Cliente == ClienteSsh.Plink)
        {
            if (Ssh.ExecutavelPlink.Length > 0 && (!Path.IsPathFullyQualified(Ssh.ExecutavelPlink)
                || !string.Equals(Path.GetFileName(Ssh.ExecutavelPlink), "plink.exe", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(Ssh.ExecutavelPlink)))
                return new Erro(Mensagens.Ler("PlinkNaoEncontrado"), Mensagens.Ler("PlinkSelecione"));
            if (Ssh.ChavePpk.Length > 0 && (!Path.IsPathFullyQualified(Ssh.ChavePpk)
                || !string.Equals(Path.GetExtension(Ssh.ChavePpk), ".ppk", StringComparison.OrdinalIgnoreCase) || !File.Exists(Ssh.ChavePpk)))
                return new Erro(Mensagens.Ler("PpkNaoEncontrada"), Mensagens.Ler("PpkEscolha"));
        }
        if (Git.FerramentaDeDiff == FerramentasDeDiff.Personalizada && Diff.FerramentaPersonalizada.Validar(Caminhos) is { } erroDiff) return erroDiff;
        if (Worktrees.EditorDaPasta.Validar(Caminhos.Editor) is { } editor) return editor;
        return RegraDeCheckout.Validar();
    }
}

/// <summary>Guarda as configurações gerais e avisa quem depende delas. Arquivo ilegível não impede o app: vale o padrão.</summary>
public sealed class ServicoDeConfiguracoes(IArmazenamento<ConfiguracoesGerais> armazenamento)
{
    public ServicoDeConfiguracoes(PastaDeDados pasta)
        : this(new Armazenamento<ConfiguracoesGerais>(pasta, "configuracoes", padrao: () => new ConfiguracoesGerais()))
    {
    }

    public event EventHandler? Alterado;

    public ConfiguracoesGerais Atual { get; private set; } = Diff.FerramentasExternasDeDiff.Detectar(armazenamento.Carregar().ValorOu(new ConfiguracoesGerais()));

    public Resultado<Nada> Salvar(ConfiguracoesGerais novas)
    {
        if (novas.Validar() is { } invalido) return Resultado.Falha<Nada>(invalido);
        novas = Diff.FerramentasExternasDeDiff.Detectar(novas);
        var gravou = armazenamento.Salvar(novas);
        if (!gravou.EhOk) return gravou;
        Atual = novas;
        Alterado?.Invoke(this, EventArgs.Empty);
        return gravou;
    }
}
