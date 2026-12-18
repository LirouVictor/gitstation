using System.Globalization;

namespace GitStation.Core.Historico;

/// <summary>Um commit que aparece no blame. <see cref="Caminho"/> é o nome do arquivo naquele commit (o blame segue renomes).</summary>
public sealed record CommitDoBlame(string Hash, string Autor, string Email, DateTimeOffset Data, string Resumo, string Caminho)
{
    public string Curto => Hash[..Math.Min(9, Hash.Length)];
}

/// <summary>Linhas seguidas (1-based, inclusivas) que vieram do mesmo commit.</summary>
public sealed record BlocoDeBlame(int Inicio, int Fim, CommitDoBlame Commit);

/// <summary>Blame de um arquivo numa revisão: o conteúdo (bytes, como está no commit) e os blocos de linhas por commit.</summary>
public sealed record BlameDoArquivo(string Caminho, string Revisao, byte[] Conteudo, IReadOnlyList<BlocoDeBlame> Blocos,
    IReadOnlyDictionary<string, string> Mensagens)
{
    /// <summary>Mensagem inteira do commit (a dica do blame); sem ela, o resumo.</summary>
    public string Mensagem(CommitDoBlame commit) => Mensagens.TryGetValue(commit.Hash, out var m) ? m : commit.Resumo;

    /// <summary>
    /// Idade de cada commit entre 0 (o mais novo do arquivo) e 1 (o mais velho), pela posição na ordem das datas. Pela posição,
    /// e não pelo tempo: um arquivo com um commit de anos atrás e o resto da semana passada ainda ganha cores distintas.
    /// </summary>
    public IReadOnlyDictionary<string, double> Idades()
    {
        var commits = Blocos.Select(b => b.Commit).DistinctBy(c => c.Hash).OrderByDescending(c => c.Data).ToArray();
        return commits.Select((c, i) => (c.Hash, Idade: commits.Length < 2 ? 0 : i / (double)(commits.Length - 1)))
            .ToDictionary(x => x.Hash, x => x.Idade);
    }
}

/// <summary>
/// Saída do <c>git blame --incremental</c>: um cabeçalho <c>hash linhaOrigem linhaFinal quantidade</c> por trecho, os dados do commit
/// só na primeira vez que ele aparece e <c>filename</c> fechando cada trecho. Os trechos vêm fora de ordem.
/// </summary>
public static class LeitorDeBlame
{
    public static IReadOnlyList<BlocoDeBlame> Ler(string saida)
    {
        var dados = new Dictionary<string, Dictionary<string, string>>();
        var trechos = new List<(int Inicio, int Quantidade, string Hash, string Caminho)>();
        string? hash = null;
        var (inicio, quantidade) = (0, 0);
        foreach (var linha in saida.Split('\n'))
        {
            var texto = linha.TrimEnd('\r');
            if (hash is null)
            {
                var partes = texto.Split(' ');
                if (partes.Length < 4 || partes[0].Length < 7) continue;
                (hash, inicio, quantidade) = (partes[0], int.Parse(partes[2], CultureInfo.InvariantCulture), int.Parse(partes[3], CultureInfo.InvariantCulture));
                dados.TryAdd(hash, []);
                continue;
            }
            var espaco = texto.IndexOf(' ');
            var (chave, valor) = espaco < 0 ? (texto, "") : (texto[..espaco], texto[(espaco + 1)..]);
            if (chave == "filename")
            {
                trechos.Add((inicio, quantidade, hash, valor));
                hash = null;
            }
            else dados[hash].TryAdd(chave, valor);
        }

        var commits = new Dictionary<string, CommitDoBlame>();
        var blocos = new List<BlocoDeBlame>();
        foreach (var t in trechos.OrderBy(t => t.Inicio))
        {
            var commit = commits.TryGetValue(t.Hash + "\0" + t.Caminho, out var c) ? c : commits[t.Hash + "\0" + t.Caminho] = Commit(t.Hash, dados[t.Hash], t.Caminho);
            var fim = t.Inicio + t.Quantidade - 1;
            if (blocos.Count > 0 && blocos[^1] is { } anterior && anterior.Commit.Hash == t.Hash && anterior.Fim + 1 == t.Inicio)
                blocos[^1] = anterior with { Fim = fim };
            else blocos.Add(new(t.Inicio, fim, commit));
        }
        return blocos;
    }

    static CommitDoBlame Commit(string hash, Dictionary<string, string> d, string caminho)
    {
        var segundos = long.TryParse(d.GetValueOrDefault("author-time"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : 0;
        var data = DateTimeOffset.FromUnixTimeSeconds(segundos).ToOffset(Fuso(d.GetValueOrDefault("author-tz")));
        return new(hash, d.GetValueOrDefault("author") ?? "", d.GetValueOrDefault("author-mail")?.Trim('<', '>') ?? "", data,
            d.GetValueOrDefault("summary") ?? "", caminho);
    }

    /// <summary><c>-0300</c> → -3 h.</summary>
    static TimeSpan Fuso(string? tz)
    {
        if (tz is not { Length: 5 } || !int.TryParse(tz.AsSpan(1, 2), CultureInfo.InvariantCulture, out var h)
            || !int.TryParse(tz.AsSpan(3, 2), CultureInfo.InvariantCulture, out var m)) return TimeSpan.Zero;
        var fuso = new TimeSpan(h, m, 0);
        return tz[0] == '-' ? -fuso : fuso;
    }
}

/// <summary>
/// Um commit do histórico de um arquivo. <see cref="Caminho"/> é o nome no commit e <see cref="CaminhoAnterior"/>, o nome no pai
/// quando o commit renomeou o arquivo. Linhas adicionadas e removidas ficam nulas em binário e em merge (sem diff no log).
/// </summary>
public sealed record CommitDoArquivo(string Hash, string Autor, string Email, DateTimeOffset Data, string Assunto, string Caminho,
    string? CaminhoAnterior, char Status, int? Adicionadas, int? Removidas)
{
    public string Curto => Hash[..Math.Min(9, Hash.Length)];

    public bool Renomeou => CaminhoAnterior is not null;

    public bool CorrespondeABusca(string termo) =>
        Hash.StartsWith(termo, StringComparison.OrdinalIgnoreCase)
        || Assunto.Contains(termo, StringComparison.OrdinalIgnoreCase)
        || Autor.Contains(termo, StringComparison.OrdinalIgnoreCase)
        || Email.Contains(termo, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Saída de <c>git log --follow --raw --numstat -z</c> com o formato <see cref="Formato"/>: um registro por commit (separados por
/// 0x1E), os campos do cabeçalho separados por NUL e, depois, a linha raw (<c>:modos objetos STATUS</c>, caminho, e o caminho novo
/// no renome) e a do numstat (<c>adicionadas\tremovidas\tcaminho</c>, ou os dois caminhos em seguida no renome).
/// </summary>
public static class LeitorDoHistoricoDoArquivo
{
    public const string Formato = "%x1e%H%x00%an%x00%ae%x00%aI%x00%s%x00";
    const int CamposDoCabecalho = 5;

    public static IReadOnlyList<CommitDoArquivo> Ler(string saida, string caminhoAtual)
    {
        var commits = new List<CommitDoArquivo>();
        var caminho = caminhoAtual;
        foreach (var registro in saida.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var campos = registro.Split('\0');
            if (campos.Length < CamposDoCabecalho) continue;
            var (status, novo, antigo, adicionadas, removidas) = LerDiff(campos.Skip(CamposDoCabecalho).Select(c => c.Trim('\n')).Where(c => c.Length > 0).ToArray());
            var data = DateTimeOffset.TryParse(campos[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : default;
            var noCommit = novo ?? caminho;
            commits.Add(new(campos[0], campos[1], campos[2], data, campos[4], noCommit, antigo, status, adicionadas, removidas));
            // Indo para trás: depois de um renome, os commits mais velhos têm o nome antigo.
            caminho = antigo ?? noCommit;
        }
        return commits;
    }

    static (char Status, string? Novo, string? Antigo, int? Adicionadas, int? Removidas) LerDiff(string[] t)
    {
        var (status, novo, antigo) = (' ', (string?)null, (string?)null);
        int? adicionadas = null, removidas = null;
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i].StartsWith(':'))
            {
                var letra = t[i].Split(' ')[^1];
                status = letra.Length > 0 ? letra[0] : 'M';
                if (status is 'R' or 'C' && i + 2 < t.Length) (antigo, novo, i) = (t[i + 1], t[i + 2], i + 2);
                else if (i + 1 < t.Length) (novo, i) = (t[i + 1], i + 1);
                continue;
            }
            var partes = t[i].Split('\t');
            if (partes.Length < 3) continue;
            adicionadas = int.TryParse(partes[0], CultureInfo.InvariantCulture, out var a) ? a : null;
            removidas = int.TryParse(partes[1], CultureInfo.InvariantCulture, out var r) ? r : null;
            if (partes[2].Length == 0) i += 2; // renome no numstat: os dois caminhos vêm em seguida
        }
        return (status, novo, status is 'R' or 'C' ? antigo : null, adicionadas, removidas);
    }
}

/// <summary>"há 3 dias", como nas ferramentas de blame. Abaixo de um minuto, "agora".</summary>
public static class DataRelativa
{
    public static string Texto(DateTimeOffset data, DateTimeOffset agora)
    {
        var passou = agora - data;
        if (passou < TimeSpan.FromMinutes(1)) return Mensagens.Ler("DataAgora");
        if (passou < TimeSpan.FromHours(1)) return Mensagens.Formatar("DataHaMinutos", (int)passou.TotalMinutes);
        if (passou < TimeSpan.FromDays(1)) return Mensagens.Formatar("DataHaHoras", (int)passou.TotalHours);
        var dias = (int)passou.TotalDays;
        if (dias == 1) return Mensagens.Ler("DataOntem");
        if (dias < 7) return Mensagens.Formatar("DataHaDias", dias);
        if (dias < 30) return Core.Plural.De(dias / 7, "HaSemanas");
        if (dias < 365) return Core.Plural.De(Math.Max(1, dias / 30), "HaMeses");
        return Core.Plural.De(dias / 365, "HaAnos");
    }

}
