using System.Text.Json;
using System.Text.Json.Nodes;

namespace GitStation.Core.Armazenamento;

/// <summary>Pasta onde ficam os dados do usuário. Testes injetam uma pasta em %TEMP%.</summary>
public sealed record PastaDeDados(string Caminho)
{
    public event Action<string>? Recuperacao;
    internal void AvisarRecuperacao(string caminho) => Recuperacao?.Invoke(caminho);

    public static PastaDeDados Padrao() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitStation"));
}

public interface IArmazenamento<T>
{
    string Arquivo { get; }

    Resultado<T> Carregar();

    Resultado<Nada> Salvar(T dados);
}

/// <summary>
/// JSON tipado com envelope <c>{"versao":N,"dados":...}</c>. Escrita atômica (arquivo temporário + troca);
/// arquivo de versão mais nova ou corrompido nunca é sobrescrito.
/// </summary>
/// <param name="migrar">Converte dados de uma versão antiga (versão lida, dados) para a atual, passo a passo.</param>
public sealed class Armazenamento<T>(
    PastaDeDados pasta,
    string nome,
    int versaoDoEsquema = 1,
    Func<T>? padrao = null,
    Func<int, JsonNode, JsonNode>? migrar = null) : IArmazenamento<T>
{
    static readonly JsonSerializerOptions _json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    readonly object _trava = new();

    public string Arquivo => Path.Combine(pasta.Caminho, nome + ".json");

    public Resultado<T> Carregar()
    {
        lock (_trava)
        {
            if (!File.Exists(Arquivo)) return PadraoOuErro();
            try
            {
                return Ler();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return Resultado.Falha<T>(Mensagens.Formatar("ArmazenamentoNaoLeu", nome), ex.Message,
                    Mensagens.Formatar("ArmazenamentoCorrijaOuApague", Arquivo));
            }
        }
    }

    public Resultado<Nada> Salvar(T dados)
    {
        lock (_trava)
        {
            try
            {
                if (File.Exists(Arquivo) && !PodeSubstituir())
                    return Resultado.Falha<Nada>(Mensagens.Formatar("ArmazenamentoVersaoMaisNova", nome), null,
                        Mensagens.Ler("ArmazenamentoAtualizeAntesDeGravar"));

                Directory.CreateDirectory(pasta.Caminho);
                var envelope = new JsonObject { ["versao"] = versaoDoEsquema, ["dados"] = JsonSerializer.SerializeToNode(dados, _json) };
                var temporario = Arquivo + ".tmp";
                File.WriteAllText(temporario, envelope.ToJsonString(_json));
                File.Move(temporario, Arquivo, overwrite: true);
                return Resultado.Ok();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return Resultado.Falha<Nada>(Mensagens.Formatar("ArmazenamentoNaoGravou", nome), ex.Message, Mensagens.Ler("ArmazenamentoConfiraPermissoes"));
            }
        }
    }

    Resultado<T> Ler()
    {
        var raiz = JsonNode.Parse(File.ReadAllText(Arquivo))?.AsObject() ?? throw new JsonException(Mensagens.Ler("ArmazenamentoArquivoVazio"));
        var versao = raiz["versao"]?.GetValue<int>() ?? 1;
        if (versao > versaoDoEsquema)
            return Resultado.Falha<T>(Mensagens.Formatar("ArmazenamentoVersaoMaisNova", nome), Mensagens.Formatar("ArmazenamentoVersoes", versao, versaoDoEsquema),
                Mensagens.Ler("ArmazenamentoAtualize"));

        var dados = raiz["dados"] ?? throw new JsonException(Mensagens.Ler("ArmazenamentoSemDados"));
        for (var v = versao; v < versaoDoEsquema; v++)
            dados = migrar?.Invoke(v, dados) ?? dados;

        return Resultado.Ok(dados.Deserialize<T>(_json) ?? throw new JsonException(Mensagens.Ler("ArmazenamentoDadosNulos")));
    }

    bool PodeSubstituir()
    {
        try { return Ler().EhOk; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            var copia = Arquivo + ".corrompido-" + Guid.NewGuid().ToString("N");
            File.Copy(Arquivo, copia);
            pasta.AvisarRecuperacao(copia);
            return true;
        }
    }

    Resultado<T> PadraoOuErro() =>
        padrao is null
            ? Resultado.Falha<T>(Mensagens.Formatar("ArmazenamentoAindaNaoExiste", nome), null, Mensagens.Ler("ArmazenamentoGraveUmaVez"))
            : Resultado.Ok(padrao());
}
