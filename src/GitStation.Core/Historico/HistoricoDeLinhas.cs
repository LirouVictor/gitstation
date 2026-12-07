using System.Globalization;
using System.Text.RegularExpressions;
using GitStation.Core.Repos;

namespace GitStation.Core.Historico;

public readonly record struct IntervaloDeLinhas(int Inicio, int Fim)
{
    public bool Valido => Inicio > 0 && Fim >= Inicio;

    public string Rotulo => Inicio == Fim ? Mensagens.Formatar("HistoricoLinha", Inicio) : Mensagens.Formatar("HistoricoLinhas", Inicio, Fim);
}

public sealed record CommitDasLinhas(CommitDoArquivo Commit, int? LinhaAnterior, int? LinhaPosterior);

public sealed partial class ExploradorGit
{
    public async Task<Resultado<IReadOnlyList<CommitDasLinhas>>> HistoricoDeLinhasAsync(string repo, string revisao,
        string caminho, IntervaloDeLinhas linhas, int limite = 500, CancellationToken cancelar = default)
    {
        if (!linhas.Valido || string.IsNullOrWhiteSpace(caminho))
            return Resultado.Falha<IReadOnlyList<CommitDasLinhas>>(Mensagens.Ler("HistoricoSelecioneTrecho"));

        var intervalo = FormattableString.Invariant($"{linhas.Inicio},{linhas.Fim}:{caminho}");
        var args = Git.Em(repo).Config("core.quotePath", "false").Comando("log")
            .Opcao("--root").Opcao("--no-merges").Opcao("--no-color").Opcao("--no-notes").Opcao("--no-show-signature")
            .Opcao("--no-ext-diff").Opcao("--no-textconv").Opcao("--src-prefix=a/").Opcao("--dst-prefix=b/")
            .Opcao("-M").Opcao($"--max-count={limite}").Opcao($"--format={LeitorDoHistoricoDoArquivo.Formato}")
            .Opcao("-L", intervalo).Opcao("--end-of-options").Argumento(revisao).Opcao("--");
        return (await git.ExecutarAsync(args, cancelar)).Mapear(s => LeitorDoHistoricoDeLinhas.Ler(s.Texto, caminho));
    }
}

internal static partial class LeitorDoHistoricoDeLinhas
{
    [GeneratedRegex(@"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex CabecalhoDoTrecho();

    [GeneratedRegex("\\\\(?:[0-7]{3}|.)")]
    private static partial Regex EscapeGit();

    [GeneratedRegex("^\x1e", RegexOptions.Multiline)]
    private static partial Regex InicioDoRegistro();

    internal static IReadOnlyList<CommitDasLinhas> Ler(string saida, string caminho)
    {
        var commits = new List<CommitDasLinhas>();
        foreach (var registro in InicioDoRegistro().Split(saida))
        {
            var partes = registro.Split('\0', 6);
            if (partes.Length != 6 || !DateTimeOffset.TryParse(partes[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)) continue;
            var (antes, depois, linhaAntes, linhaDepois) = LerPatch(partes[5], caminho);
            var status = antes is null ? 'A' : depois is null ? 'D' : antes != depois ? 'R' : 'M';
            commits.Add(new(new(partes[0], partes[1], partes[2], data, partes[4], depois ?? antes ?? caminho,
                status == 'R' ? antes : null, status, null, null), linhaAntes, linhaDepois));
            caminho = antes ?? depois ?? caminho;
        }
        return commits;
    }

    static (string? Antes, string? Depois, int? LinhaAntes, int? LinhaDepois) LerPatch(string patch, string caminho)
    {
        string? antes = caminho, depois = caminho;
        int? linhaAntes = null, linhaDepois = null;
        int linhaA = 0, linhaB = 0;
        foreach (var linha in patch.Split('\n'))
        {
            if (linha.StartsWith("@@ ", StringComparison.Ordinal) && CabecalhoDoTrecho().Match(linha) is { Success: true } h)
            {
                if (linhaAntes is not null || linhaDepois is not null) break;
                linhaA = int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture);
                linhaB = int.Parse(h.Groups[2].Value, CultureInfo.InvariantCulture);
            }
            else if (linhaA > 0 || linhaB > 0)
            {
                if (linha.StartsWith('-')) { linhaAntes ??= linhaA; linhaA++; }
                else if (linha.StartsWith('+')) { linhaDepois ??= linhaB; linhaB++; }
                else if (linha.StartsWith(' ')) { linhaA++; linhaB++; }
            }
            else if (linha.StartsWith("--- ", StringComparison.Ordinal)) antes = CaminhoDoPatch(linha[4..]);
            else if (linha.StartsWith("+++ ", StringComparison.Ordinal)) depois = CaminhoDoPatch(linha[4..]);
        }
        return (antes, depois, linhaAntes, linhaDepois);
    }

    static string? CaminhoDoPatch(string valor)
    {
        valor = valor.TrimEnd('\r', '\t');
        if (valor == "/dev/null") return null;
        if (valor.Length >= 2 && valor[0] == '"' && valor[^1] == '"')
            valor = EscapeGit().Replace(valor[1..^1], m => m.Value[1] switch
            {
                'a' => "\a", 'b' => "\b", 't' => "\t", 'n' => "\n", 'v' => "\v", 'f' => "\f", 'r' => "\r",
                >= '0' and <= '7' when m.Length == 4 => ((char)Convert.ToInt32(m.Value[1..], 8)).ToString(),
                _ => m.Value[1..],
            });
        return valor.StartsWith("a/", StringComparison.Ordinal) || valor.StartsWith("b/", StringComparison.Ordinal) ? valor[2..] : valor;
    }
}
