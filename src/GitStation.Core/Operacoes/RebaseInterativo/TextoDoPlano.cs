using GitStation.Core.Historico;

namespace GitStation.Core.Operacoes.RebaseInterativo;

/// <param name="Linha">Linha do texto com o problema, contando de 1; 0 quando o problema é o texto todo.</param>
public sealed record ErroNoTexto(int Linha, string Mensagem);

public sealed record LeituraDoTexto(IReadOnlyList<PassoDoPlano> Passos, ErroNoTexto? Erro)
{
    public bool EhOk => Erro is null;
}

/// <summary>O plano no formato do arquivo de rebase do git, para quem prefere editar texto.</summary>
public static class TextoDoPlano
{
    internal static readonly Dictionary<string, AcaoDoPasso> Acoes = new(StringComparer.Ordinal)
    {
        ["pick"] = AcaoDoPasso.Pick, ["p"] = AcaoDoPasso.Pick,
        ["reword"] = AcaoDoPasso.Reword, ["r"] = AcaoDoPasso.Reword,
        ["edit"] = AcaoDoPasso.Edit, ["e"] = AcaoDoPasso.Edit,
        ["squash"] = AcaoDoPasso.Squash, ["s"] = AcaoDoPasso.Squash,
        ["fixup"] = AcaoDoPasso.Fixup, ["f"] = AcaoDoPasso.Fixup,
        ["drop"] = AcaoDoPasso.Drop, ["d"] = AcaoDoPasso.Drop,
        ["exec"] = AcaoDoPasso.Exec, ["x"] = AcaoDoPasso.Exec,
        ["break"] = AcaoDoPasso.Break, ["b"] = AcaoDoPasso.Break,
    };

    public static string Palavra(AcaoDoPasso acao) => acao.ToString().ToLowerInvariant();

    public static string Escrever(IReadOnlyList<PassoDoPlano> passos, IReadOnlyList<CommitResumido> commits)
    {
        var porHash = commits.ToDictionary(c => c.Hash, StringComparer.Ordinal);
        return string.Join('\n', passos.Select(p => p.Acao switch
        {
            AcaoDoPasso.Exec => "exec " + p.Comando,
            AcaoDoPasso.Break => "break",
            _ => porHash.TryGetValue(p.Hash, out var c) ? $"{Palavra(p.Acao)} {c.Curto} {c.Assunto}" : $"{Palavra(p.Acao)} {p.Hash}",
        })) + "\n";
    }

    /// <summary>Lê e valida o texto; o erro aponta a primeira linha com problema.</summary>
    /// <param name="commits">Commits que o texto pode citar: os do plano e os de fora já resolvidos.</param>
    /// <param name="obrigatorios">Commits que não podem sumir do texto (os da branch); sem eles, todos os de <paramref name="commits"/>.</param>
    /// <param name="apelidos">Referência escrita no texto (branch, tag, hash) já resolvida para o hash inteiro.</param>
    public static LeituraDoTexto Ler(string texto, IReadOnlyList<CommitResumido> commits, IReadOnlyCollection<string>? obrigatorios = null,
        IReadOnlyDictionary<string, string>? apelidos = null)
    {
        var passos = new List<PassoDoPlano>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var linhas = Linhas(texto);
        for (var i = 0; i < linhas.Length; i++)
        {
            var linha = linhas[i].Trim();
            if (linha.Length == 0 || linha.StartsWith('#')) continue;
            var (passo, erro) = LerLinha(linha, commits, apelidos);
            if (erro is not null) return Falha(i + 1, erro);
            if (passo!.EhCommit && !vistos.Add(passo.Hash))
                return Falha(i + 1, Mensagens.Formatar("PlanoCommitRepetido", PlanoDeRebase.Curto(passo.Hash)));
            passos.Add(passo);
        }

        var exigidos = obrigatorios ?? [.. commits.Select(c => c.Hash)];
        var faltando = commits.FirstOrDefault(c => exigidos.Contains(c.Hash) && !vistos.Contains(c.Hash));
        if (faltando is not null) return Falha(0, Mensagens.Formatar("PlanoCommitFaltando", faltando.Curto));
        var deFora = commits.Select(c => c.Hash).Where(h => !exigidos.Contains(h));
        return PlanoDeRebase.Validar(passos, exigidos, deFora) is { } invalido ? Falha(0, invalido.Causa) : new(passos, null);
    }

    /// <summary>
    /// Referências de commit que o texto cita e que não são de nenhum dos <paramref name="commits"/>, com a linha (de 1):
    /// podem ser um commit de outra branch ou tag, a resolver no git antes de <see cref="Ler"/>.
    /// </summary>
    public static IReadOnlyList<(int Linha, string Referencia)> ReferenciasDeFora(string texto, IReadOnlyList<CommitResumido> commits)
    {
        var achadas = new List<(int, string)>();
        var linhas = Linhas(texto);
        for (var i = 0; i < linhas.Length; i++)
        {
            var partes = linhas[i].Trim().Split([' ', '\t'], 3, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2 || partes[0].StartsWith('#') || !Acoes.TryGetValue(partes[0], out var acao)
                || acao is AcaoDoPasso.Exec or AcaoDoPasso.Break) continue;
            if (Achados(partes[1], commits).Count == 0) achadas.Add((i + 1, partes[1]));
        }
        return achadas;
    }

    static (PassoDoPlano? Passo, string? Erro) LerLinha(string linha, IReadOnlyList<CommitResumido> commits, IReadOnlyDictionary<string, string>? apelidos)
    {
        var partes = linha.Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
        if (!Acoes.TryGetValue(partes[0], out var acao)) return (null, Mensagens.Formatar("PlanoAcaoInvalida", partes[0]));
        var resto = partes.Length > 1 ? partes[1].Trim() : "";
        if (acao == AcaoDoPasso.Break) return resto.Length == 0 ? (new(acao), null) : (null, Mensagens.Ler("PlanoBreakSozinho"));
        if (acao == AcaoDoPasso.Exec) return resto.Length > 0 ? (new(acao, Comando: resto), null) : (null, Mensagens.Ler("PlanoExecSemComando"));

        var referencia = resto.Split([' ', '\t'], 2)[0];
        if (referencia.Length == 0) return (null, Mensagens.Ler("PlanoLinhaSemCommit"));
        var achados = Achados(referencia, commits);
        if (achados.Count == 0 && apelidos?.GetValueOrDefault(referencia) is { } hash && commits.Any(c => c.Hash == hash)) return (new(acao, hash), null);
        return achados.Count == 1 ? (new(acao, achados[0].Hash), null) : (null, Mensagens.Formatar("PlanoCommitDesconhecido", referencia));
    }

    static List<CommitResumido> Achados(string referencia, IReadOnlyList<CommitResumido> commits) =>
        referencia.Length < 4 ? [] : [.. commits.Where(c => c.Hash.StartsWith(referencia, StringComparison.OrdinalIgnoreCase)).Take(2)];

    static string[] Linhas(string texto) => texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    static LeituraDoTexto Falha(int linha, string mensagem) => new([], new(linha, mensagem));
}
