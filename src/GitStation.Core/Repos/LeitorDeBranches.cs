using System.Globalization;

namespace GitStation.Core.Repos;

/// <param name="Situacao">Relação com o upstream, em português: "em dia", "2 à frente", "1 atrás", "sem upstream", "upstream sumiu".</param>
public sealed record BranchLocal(string Nome, string Commit, DateTimeOffset? Data, string Autor, string Assunto, string Upstream, string Situacao, bool Atual);

/// <summary>As branches locais de um repositório, com o último commit e a relação com o upstream (uma chamada ao git).</summary>
public sealed class LeitorDeBranches(IGit git)
{
    const char Separador = '\u001f';

    public async Task<Resultado<IReadOnlyList<BranchLocal>>> ListarAsync(string repo, CancellationToken cancelar = default)
    {
        var formato = string.Join("%1f", "%(refname:short)", "%(objectname:short)", "%(committerdate:iso-strict)", "%(authorname)",
            "%(contents:subject)", "%(upstream:short)", "%(upstream:track,nobracket)", "%(HEAD)");
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--format=" + formato)
            .Opcao("--sort=-committerdate").Argumento("refs/heads"), cancelar);
        if (!saida.EhOk) return Resultado.Falha<IReadOnlyList<BranchLocal>>(saida.Erro);
        return Resultado.Ok<IReadOnlyList<BranchLocal>>([.. saida.Valor.Linhas().Select(Ler).OfType<BranchLocal>()]);
    }

    internal static BranchLocal? Ler(string linha)
    {
        var p = linha.Split(Separador);
        if (p.Length < 8 || p[0].Length == 0) return null;
        DateTimeOffset? data = DateTimeOffset.TryParse(p[2], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        return new BranchLocal(p[0], p[1], data, p[3], p[4], p[5], Situacao(p[5], p[6]), p[7].Trim() == "*");
    }

    /// <summary>Traduz o "%(upstream:track)" do git ("ahead 2, behind 1", "gone").</summary>
    internal static string Situacao(string upstream, string trilha)
    {
        if (upstream.Length == 0) return Mensagens.Ler("EstadoSemUpstream");
        if (trilha.Contains("gone", StringComparison.Ordinal)) return Mensagens.Ler("UpstreamSumiu");
        var partes = new List<string>();
        foreach (var item in trilha.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (tipo, numero) = (item.Split(' ')[0], item.Split(' ').LastOrDefault() ?? "");
            if (tipo == "ahead") partes.Add(Mensagens.Formatar("BranchAFrente", numero));
            else if (tipo == "behind") partes.Add(Mensagens.Formatar("BranchAtras", numero));
        }
        return partes.Count == 0 ? Mensagens.Ler("EstadoEmDia") : string.Join(", ", partes);
    }
}
