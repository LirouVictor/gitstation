namespace GitStation.Core.Diff;

/// <summary>
/// Quem é quem num conflito. No git "ours" é o lado atual e "theirs" o que está entrando, mas no rebase isso se
/// inverte (ours = a nova base, theirs = o seu commit sendo reaplicado): cada lado ganha o nome que faz sentido.
/// </summary>
public sealed record LadosConflito
{
    public string Operacao { get; init; } = "conflito";

    public string TituloEntrando { get; init; } = Mensagens.Ler("LadoCommit");

    public string DetalheEntrando { get; init; } = "";

    public string UsarEntrando { get; init; } = Mensagens.Ler("LadoUsarDoCommit");

    public string CurtoEntrando { get; init; } = "commit";

    public string TituloAtual { get; init; } = Mensagens.Ler("LadoBranch");

    public string DetalheAtual { get; init; } = "";

    public string UsarAtual { get; init; } = Mensagens.Ler("LadoUsarDaBranch");

    public string CurtoAtual { get; init; } = "branch";
}

public sealed class LeitorDeLados(IGit git)
{
    public async Task<LadosConflito> LerAsync(string repo, CancellationToken cancelar = default)
    {
        var pastaGit = (await SaidaAsync(repo, cancelar, "rev-parse", "--absolute-git-dir")).Replace('/', Path.DirectorySeparatorChar);
        bool Tem(string nome) => pastaGit.Length > 0 && (File.Exists(Path.Combine(pastaGit, nome)) || Directory.Exists(Path.Combine(pastaGit, nome)));
        Task<string> Commit(string referencia) => SaidaAsync(repo, cancelar, "log", "-1", "--format=%h  %s", referencia);

        if (Tem("rebase-merge") || Tem("rebase-apply"))
        {
            return new()
            {
                Operacao = "rebase",
                DetalheEntrando = await Commit("REBASE_HEAD") + Mensagens.Ler("LadoSeuCommit"),
                TituloAtual = Mensagens.Ler("LadoNovaBase"),
                UsarAtual = Mensagens.Ler("LadoUsarDaNovaBase"),
                CurtoAtual = Mensagens.Ler("LadoNovaBaseCurto"),
                DetalheAtual = await Commit("HEAD") + Mensagens.Ler("LadoOndeAplica"),
            };
        }
        // Os lados levam o nome do que são (develop, feature/x, commit, stash) em vez de "atual" e "o que entra".
        var branch = await SaidaAsync(repo, cancelar, "rev-parse", "--abbrev-ref", "HEAD");
        var lados = new LadosConflito { DetalheAtual = Mensagens.Ler("LadoComoEstaHoje") };
        if (branch.Length > 0 && branch != "HEAD")
            lados = lados with { TituloAtual = branch, UsarAtual = Mensagens.Formatar("LadoManter", branch), CurtoAtual = branch };
        if (Tem("CHERRY_PICK_HEAD"))
            return lados with { Operacao = "cherry-pick", DetalheEntrando = await Commit("CHERRY_PICK_HEAD") + Mensagens.Ler("LadoSendoAplicado") };
        if (Tem("REVERT_HEAD"))
        {
            return lados with
            {
                Operacao = "revert",
                TituloEntrando = Mensagens.Ler("LadoReversao"),
                UsarEntrando = Mensagens.Ler("LadoUsarDaReversao"),
                CurtoEntrando = Mensagens.Ler("LadoReversaoCurto"),
                DetalheEntrando = Mensagens.Formatar("LadoDesfazendo", await Commit("REVERT_HEAD")),
            };
        }
        if (Tem("MERGE_HEAD"))
        {
            var mensagem = PrimeiraLinha(Path.Combine(pastaGit, "MERGE_MSG"));
            var nome = BranchDaMensagem(mensagem) ?? Mensagens.Ler("LadoBranchMesclada");
            return lados with
            {
                Operacao = "merge",
                TituloEntrando = nome,
                UsarEntrando = Mensagens.Formatar("LadoUsarDa", nome),
                CurtoEntrando = nome,
                DetalheEntrando = await Commit("MERGE_HEAD") + Mensagens.Ler("LadoSendoMesclada"),
            };
        }
        return lados with
        {
            Operacao = "stash",
            TituloEntrando = "Stash",
            UsarEntrando = Mensagens.Ler("LadoUsarDoStash"),
            CurtoEntrando = "stash",
            DetalheEntrando = Mensagens.Ler("LadoStashAplicado"),
        };
    }

    /// <summary>"Merge branch 'feature/x' into develop" ou "Merge remote-tracking branch 'origin/x'" → o nome da branch.</summary>
    internal static string? BranchDaMensagem(string? mensagem)
    {
        if (mensagem is null) return null;
        var inicio = mensagem.IndexOf('\'', StringComparison.Ordinal);
        var fim = inicio < 0 ? -1 : mensagem.IndexOf('\'', inicio + 1);
        return fim > inicio + 1 ? mensagem[(inicio + 1)..fim] : null;
    }

    static string? PrimeiraLinha(string caminho) =>
        File.Exists(caminho) ? File.ReadLines(caminho).FirstOrDefault(l => l.Length > 0) : null;

    async Task<string> SaidaAsync(string repo, CancellationToken cancelar, params string[] argumentos)
    {
        var args = Git.Em(repo).Comando(argumentos[0]);
        foreach (var argumento in argumentos.Skip(1)) args = args.Argumento(argumento);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        return saida.Sucesso ? saida.Texto.Trim() : "";
    }
}
