using GitStation.Core.Armazenamento;

namespace GitStation.Core.Configuracoes;

public static class FerramentasDeDiff
{
    public const string Interno = "interno";
    public const string Tortoise = "tortoise";
    public const string WinMerge = "winmerge";

    public static IReadOnlyList<string> Todas { get; } = [Interno, Tortoise, WinMerge];

    public static string Nome(string id) => id switch
    {
        Tortoise => "TortoiseGit",
        WinMerge => "WinMerge",
        _ => "GitStation (interno)",
    };

    /// <summary>Valor desconhecido ou vazio vira o interno (mesma regra do Git Manager).</summary>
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

public sealed record RegraDeCheckout
{
    public bool Ligada { get; init; }
    public IReadOnlyList<string> Origens { get; init; } = [];
    public string ArquivoXml { get; init; } = "pom.xml";
    public string Propriedade { get; init; } = "properties/version";
    public string GrupoDestino { get; init; } = "";

    public Erro? Validar()
    {
        if (!Ligada) return null;
        if (Origens.Count == 0 || string.IsNullOrWhiteSpace(GrupoDestino))
            return new Erro("Informe os projetos de origem e o grupo de destino da regra de checkout.");
        if (string.IsNullOrWhiteSpace(ArquivoXml) || Path.IsPathRooted(ArquivoXml)
            || ArquivoXml.Split('/', '\\').Any(p => p is ".." or "." or ""))
            return new Erro("Informe o caminho do XML relativo à raiz do repositório.");
        if (Propriedade.Split('/').Any(string.IsNullOrWhiteSpace))
            return new Erro("Informe o caminho da propriedade no XML, separado por barras.");
        return null;
    }
}

public sealed record ConfigDeGit
{
    public string FerramentaDeDiff { get; init; } = FerramentasDeDiff.Interno;

    /// <summary>Intervalo do fetch automático, de 1 a 240 minutos. Ligar e desligar fica na janela principal.</summary>
    public int FetchMinutos { get; init; } = 10;

    /// <summary>Última escolha da caixa "tags" do Fetch manual.</summary>
    public bool FetchComTags { get; init; }
}

public sealed record ConfigDeCaminhos
{

    public string WinMerge { get; init; } = "";

    /// <summary>Pasta bin do TortoiseGit; vazio = procurar nos lugares de costume.</summary>
    public string TortoiseGit { get; init; } = "";
}

/// <summary>Conteúdo de <c>configuracoes.json</c>. Raiz dos projetos, proteção de branches e perfis têm arquivo próprio.</summary>
public sealed record ConfiguracoesGerais
{
    public ConfigDeGit Git { get; init; } = new();


    public ConfigDeCaminhos Caminhos { get; init; } = new();

    public ConfigDeSsh Ssh { get; init; } = new();

    public RegraDeCheckout RegraDeCheckout { get; init; } = new();


    /// <summary>Nulo se pode gravar; senão, o motivo.</summary>
    public Erro? Validar()
    {
        if (Git.FetchMinutos is < 1 or > 240) return new Erro("Intervalo do fetch inválido", $"{Git.FetchMinutos} minutos.", "Use de 1 a 240 minutos.");
        if (!FerramentasDeDiff.Todas.Contains(Git.FerramentaDeDiff)) return new Erro("Ferramenta de diff desconhecida", Git.FerramentaDeDiff);
        if (Ssh.Cliente == ClienteSsh.Plink)
        {
            if (Ssh.ExecutavelPlink.Length > 0 && (!Path.IsPathFullyQualified(Ssh.ExecutavelPlink)
                || !string.Equals(Path.GetFileName(Ssh.ExecutavelPlink), "plink.exe", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(Ssh.ExecutavelPlink)))
                return new Erro("Plink não encontrado", "Selecione o plink.exe do PuTTY ou deixe o campo vazio para usar o padrão.");
            if (Ssh.ChavePpk.Length > 0 && (!Path.IsPathFullyQualified(Ssh.ChavePpk)
                || !string.Equals(Path.GetExtension(Ssh.ChavePpk), ".ppk", StringComparison.OrdinalIgnoreCase) || !File.Exists(Ssh.ChavePpk)))
                return new Erro("Chave .ppk não encontrada", "Escolha uma chave existente ou deixe o campo vazio para usar o Pageant.");
        }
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

    public ConfiguracoesGerais Atual { get; private set; } = armazenamento.Carregar().ValorOu(new ConfiguracoesGerais());

    public Resultado<Nada> Salvar(ConfiguracoesGerais novas)
    {
        if (novas.Validar() is { } invalido) return Resultado.Falha<Nada>(invalido);
        var gravou = armazenamento.Salvar(novas);
        if (!gravou.EhOk) return gravou;
        Atual = novas;
        Alterado?.Invoke(this, EventArgs.Empty);
        return gravou;
    }
}
