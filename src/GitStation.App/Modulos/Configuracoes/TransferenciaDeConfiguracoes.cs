using System.IO;
using System.Text.Json;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Tema;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Configuracoes;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;
using GitStation.Core.Protecao;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Configuracoes;

public sealed record PacoteDeConfiguracoes(string Formato, int Versao, Dictionary<string, JsonElement> Configuracoes);

public sealed class TransferenciaDeConfiguracoes(PastaDeDados pasta)
{
    // Identificadores das seções (o texto exibido vem do PainelTransferencia).
    public const string Projetos = "projetos";
    public const string Git = "git";
    public const string Protecao = "protecao";
    public const string Aparencia = "aparencia";
    public const string Janela = "janela";
    const string Formato = "gitstation-configuracoes";
    const int Versao = 1;
    const int LimiteDeBytes = 5 * 1024 * 1024;
    static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    sealed record Arquivo(string Nome, string Secao, Func<JsonElement, JsonElement?, JsonElement> Normalizar);

    sealed record Alteracao(string Destino, JsonElement Dados, byte[]? Anterior);

    static readonly Arquivo[] _arquivos =
    [
        Definir<CatalogoDeProjetos>("projetos", Projetos, (valor, _) =>
        {
            if (valor.Validar() is { } erro) throw new JsonException(erro.ToString());
            return valor;
        }),
        Definir<ConfiguracoesGerais>("configuracoes", Git, (valor, local) =>
        {
            if (!Enum.IsDefined(valor.Ssh.Cliente)) throw new JsonException(Textos.Ler("TransfSshDesconhecido"));
            var portavel = valor with
            {
                // O executável e os argumentos personalizados pertencem somente à máquina local.
                Git = valor.Git.FerramentaDeDiff == FerramentasDeDiff.Personalizada
                    ? valor.Git with { FerramentaDeDiff = FerramentasDeDiff.Interno } : valor.Git,
                Caminhos = new(),
                Ssh = new() { Cliente = valor.Ssh.Cliente },
            };
            if (portavel.Validar() is { } erro) throw new JsonException(erro.ToString());
            return portavel with
            {
                Caminhos = local?.Caminhos ?? new(),
                Ssh = portavel.Ssh with { ExecutavelPlink = local?.Ssh.ExecutavelPlink ?? "", ChavePpk = local?.Ssh.ChavePpk ?? "" },
            };
        }),
        Definir<ConfigDeProtecao>("protecao", Protecao, (valor, _) =>
        {
            if (valor.Branches is null || valor.Tipos is null) throw new JsonException(Textos.Ler("TransfProtecaoInvalida"));
            return valor;
        }),
        Definir<PreferenciasDeAparencia>("aparencia", Aparencia, (valor, local) =>
        {
            if (valor.Atalhos is null) throw new JsonException(Textos.Ler("TransfAtalhosInvalidos"));
            return valor with { Icones = local?.Icones ?? new() };
        }),
        Definir<PreferenciasDeTema>("tema", Aparencia),
        Definir<ArquivoDeTemasPrivados>("temas-privados", Aparencia, (valor, local) =>
        {
            if (valor.Temas is null || valor.Temas.Any(t => t?.Montar() is null)) throw new JsonException(Textos.Ler("TransfTemaInvalido"));
            return valor with { Temas = [.. valor.Temas.Select(t => t with { Emblema = local?.Temas.FirstOrDefault(l => l.Id == t.Id)?.Emblema })] };
        }),
        Definir<PreferenciasDaJanela>(PreferenciasDaJanela.Nome, Janela, (valor, local) =>
            valor with { OcultarAvisoWebView = local?.OcultarAvisoWebView ?? false }),

    ];

    public static IReadOnlyList<string> Secoes { get; } = [Projetos, Git, Protecao, Aparencia, Janela];

    // Seções que existiam em versões antigas: um backup que as traz ainda é aceito, e elas são ignoradas.
    static readonly string[] _descontinuadas = ["perfis"];
    string Pendente => Path.Combine(pasta.Caminho, "importacao-pendente.json");
    public bool TemPendente => File.Exists(Pendente);

    public Resultado<Nada> CancelarPendente() => Proteger(() =>
    {
        File.Delete(Pendente);
        return new Nada();
    });

    public Resultado<Nada> Exportar(string destino, IReadOnlyList<string> secoes) => Proteger(() =>
    {
        var pastaInterna = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pasta.Caminho)) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(destino).StartsWith(pastaInterna, StringComparison.OrdinalIgnoreCase))
            throw new IOException(Textos.Ler("TransfDestinoInterno"));
        var pacote = Novo();
        foreach (var item in _arquivos.Where(a => secoes.Contains(a.Secao) && File.Exists(Caminho(a))))
            pacote.Configuracoes.Add(item.Nome, item.Normalizar(LerDados(File.ReadAllBytes(Caminho(item))), null));
        if (pacote.Configuracoes.Count == 0) throw new JsonException(Textos.Ler("TransfNenhumaSalva"));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(pacote, _json);
        if (bytes.Length > LimiteDeBytes) throw new JsonException(Textos.Ler("TransfExcede"));
        Gravar(destino, bytes);
        return new Nada();
    });

    public static Resultado<PacoteDeConfiguracoes> Ler(string origem) => Proteger(() =>
    {
        using var arquivo = File.OpenRead(origem);
        if (arquivo.Length > LimiteDeBytes) throw new JsonException(Textos.Ler("TransfExcede"));
        return Normalizar(JsonSerializer.Deserialize<PacoteDeConfiguracoes>(arquivo, _json));
    });

    public static IReadOnlyList<string> Disponiveis(PacoteDeConfiguracoes pacote) =>
        [.. _arquivos.Where(a => pacote.Configuracoes.ContainsKey(a.Nome)).Select(a => a.Secao).Distinct()];

    public Resultado<Nada> Agendar(PacoteDeConfiguracoes pacote, IReadOnlyList<string> secoes) => Proteger(() =>
    {
        pacote = Normalizar(pacote);
        var escolhido = Novo();
        foreach (var item in _arquivos.Where(a => secoes.Contains(a.Secao)))
            if (pacote.Configuracoes.TryGetValue(item.Nome, out var dados))
                escolhido.Configuracoes.Add(item.Nome, dados);
        escolhido = Normalizar(escolhido);
        PrepararAlteracoes(escolhido);
        Directory.CreateDirectory(pasta.Caminho);
        Gravar(Pendente, JsonSerializer.SerializeToUtf8Bytes(escolhido, _json));
        return new Nada();
    });

    public Resultado<string?> AplicarPendente()
    {
        if (!TemPendente) return Resultado.Ok<string?>(null);
        var pacote = Ler(Pendente);
        return pacote.Encadear(dados => Proteger<string?>(() =>
        {
            var alteracoes = PrepararAlteracoes(dados);
            var backup = Path.Combine(pasta.Caminho, "backups", "config-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            foreach (var item in alteracoes.Where(a => a.Anterior is not null))
                File.WriteAllBytes(Path.Combine(backup, Path.GetFileName(item.Destino)), item.Anterior!);

            var gravadas = new List<Alteracao>();
            try
            {
                foreach (var item in alteracoes)
                {
                    Gravar(item.Destino, JsonSerializer.SerializeToUtf8Bytes(new { versao = Versao, dados = item.Dados }, _json));
                    gravadas.Add(item);
                }
                File.Delete(Pendente);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                foreach (var item in Enumerable.Reverse(gravadas))
                {
                    if (item.Anterior is { } anterior) Gravar(item.Destino, anterior);
                    else File.Delete(item.Destino);
                }
                throw new IOException(Textos.Formatar("TransfFalhaAoAplicar", backup), ex);
            }
            return backup;
        }));
    }

    static PacoteDeConfiguracoes Novo() => new(Formato, Versao, new(StringComparer.Ordinal));

    static PacoteDeConfiguracoes Normalizar(PacoteDeConfiguracoes? pacote)
    {
        if (pacote is not { Formato: Formato, Versao: Versao } || pacote.Configuracoes is null || pacote.Configuracoes.Count == 0)
            throw new JsonException(Textos.Ler("TransfFormatoInvalido"));
        if (pacote.Configuracoes.Keys.Any(nome => !_arquivos.Any(a => a.Nome == nome) && !_descontinuadas.Contains(nome)))
            throw new JsonException(Textos.Ler("TransfDesconhecida"));
        var seguro = Novo();
        foreach (var item in _arquivos)
            if (pacote.Configuracoes.TryGetValue(item.Nome, out var dados))
                seguro.Configuracoes.Add(item.Nome, item.Normalizar(dados, null));
        return seguro;
    }

    List<Alteracao> PrepararAlteracoes(PacoteDeConfiguracoes pacote)
    {
        var alteracoes = new List<Alteracao>();
        foreach (var item in _arquivos)
        {
            if (!pacote.Configuracoes.TryGetValue(item.Nome, out var dados)) continue;
            var caminho = Caminho(item);
            var anterior = File.Exists(caminho) ? File.ReadAllBytes(caminho) : null;
            var local = anterior is null ? (JsonElement?)null : LerDados(anterior);
            alteracoes.Add(new(caminho, item.Normalizar(dados, local), anterior));
        }

        if (pacote.Configuracoes.ContainsKey("projetos") || pacote.Configuracoes.ContainsKey("configuracoes"))
        {
            var regra = LerComPacote<ConfiguracoesGerais>(pacote, "configuracoes")?.RegraDeCheckout;
            var catalogo = LerComPacote<CatalogoDeProjetos>(pacote, "projetos");
            if (regra is { Ligada: true } && regra.Todos.Any(a => !string.IsNullOrWhiteSpace(a.GrupoDestino)
                && catalogo?.Obter(a.GrupoDestino) is null))
                throw new JsonException(Textos.Ler("TransfRegraSemGrupo"));
        }
        return alteracoes;
    }

    T? LerComPacote<T>(PacoteDeConfiguracoes pacote, string nome) where T : class
    {
        if (pacote.Configuracoes.TryGetValue(nome, out var dados)) return dados.Deserialize<T>(_json);
        var caminho = Path.Combine(pasta.Caminho, nome + ".json");
        return File.Exists(caminho) ? LerDados(File.ReadAllBytes(caminho)).Deserialize<T>(_json) : null;
    }

    string Caminho(Arquivo arquivo) => Path.GetFullPath(Path.Combine(pasta.Caminho, arquivo.Nome + ".json"));

    static Arquivo Definir<T>(string nome, string secao, Func<T, T?, T>? normalizar = null) where T : class =>
        new(nome, secao, (dados, local) =>
        {
            var valor = dados.Deserialize<T>(_json) ?? throw new JsonException(Textos.Formatar("TransfDadosInvalidos", nome));
            return JsonSerializer.SerializeToElement(normalizar is null ? valor : normalizar(valor, local?.Deserialize<T>(_json)), _json);
        });

    static JsonElement LerDados(byte[] bytes)
    {
        using var documento = JsonDocument.Parse(bytes);
        var raiz = documento.RootElement;
        if (!raiz.TryGetProperty("versao", out var versao) || versao.GetInt32() != Versao || !raiz.TryGetProperty("dados", out var dados))
            throw new JsonException(Textos.Ler("TransfVersaoIncompativel"));
        return dados.Clone();
    }

    static void Gravar(string destino, byte[] dados)
    {
        var temporario = destino + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporario, dados);
            File.Move(temporario, destino, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporario)) File.Delete(temporario);
        }
    }

    static Resultado<T> Proteger<T>(Func<T> operacao)
    {
        try { return Resultado.Ok(operacao()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException
            or InvalidOperationException or NullReferenceException or FormatException)
        {
            return Resultado.Falha<T>(Textos.Ler("TransfTitulo"), ex.Message);
        }
    }
}
