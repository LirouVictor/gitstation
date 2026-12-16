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

    /// <summary>Revisão do lado atual (ours, estágio 2): o HEAD, também no rebase (a nova base).</summary>
    public string RevisaoAtual { get; init; } = "HEAD";

    /// <summary>Commit do lado que vem (theirs, estágio 3): MERGE_HEAD, CHERRY_PICK_HEAD ou REBASE_HEAD; nulo quando não há um commit a consultar.</summary>
    public string? RevisaoEntrando { get; init; }

    /// <summary>Onde consultar blame e histórico do arquivo no lado atual, ou por que não dá.</summary>
    public ConsultaDoLado ConsultaAtual(string codigo) =>
        codigo is "DU" or "UA" or "DD" ? new(null, Mensagens.Formatar("ConflitoLadoSemArquivo", TituloAtual, ServicoConflito.Descricao(codigo)))
            : new(RevisaoAtual, null);

    /// <summary>Onde consultar blame e histórico do arquivo no lado que vem, ou por que não dá.</summary>
    public ConsultaDoLado ConsultaEntrando(string codigo) =>
        codigo is "UD" or "AU" or "DD" ? new(null, Mensagens.Formatar("ConflitoLadoSemArquivo", TituloEntrando, ServicoConflito.Descricao(codigo)))
            : RevisaoEntrando is null ? new(null, Mensagens.Formatar("ConflitoLadoSemCommit", TituloEntrando))
            : new(RevisaoEntrando, null);
}

public sealed class LeitorDeLados(IGit git)
{
    public async Task<LadosConflito> LerAsync(string repo, CancellationToken cancelar = default)
    {
        // Os dois só leem: rodam juntos (um processo de git custa ~50 ms no Windows).
        var lendoPasta = SaidaAsync(repo, cancelar, "rev-parse", "--absolute-git-dir");
        var lendoBranch = SaidaAsync(repo, cancelar, "rev-parse", "--abbrev-ref", "HEAD");
        var pastaGit = (await lendoPasta).Replace('/', Path.DirectorySeparatorChar);
        var branch = await lendoBranch;
        bool Tem(string nome) => pastaGit.Length > 0 && (File.Exists(Path.Combine(pastaGit, nome)) || Directory.Exists(Path.Combine(pastaGit, nome)));
        Task<string> Commit(string referencia) => SaidaAsync(repo, cancelar, "log", "-1", "--format=%h  %s", referencia);

        // O git am usa a pasta rebase-apply, mas não inverte os lados: o atual é a branch e o que vem é o patch.
        var am = Tem(Path.Combine("rebase-apply", "applying"));
        if (!am && (Tem("rebase-merge") || Tem("rebase-apply")))
        {
            var (seu, onde) = (Commit("REBASE_HEAD"), Commit("HEAD"));
            return new()
            {
                Operacao = "rebase",
                DetalheEntrando = await seu + Mensagens.Ler("LadoSeuCommit"),
                RevisaoEntrando = "REBASE_HEAD",
                TituloAtual = Mensagens.Ler("LadoNovaBase"),
                UsarAtual = Mensagens.Ler("LadoUsarDaNovaBase"),
                CurtoAtual = Mensagens.Ler("LadoNovaBaseCurto"),
                DetalheAtual = await onde + Mensagens.Ler("LadoOndeAplica"),
            };
        }
        // Os lados levam o nome do que são (develop, feature/x, commit, stash) em vez de "atual" e "o que entra".
        var lados = new LadosConflito { DetalheAtual = Mensagens.Ler("LadoComoEstaHoje") };
        if (branch.Length > 0 && branch != "HEAD")
            lados = lados with { TituloAtual = branch, UsarAtual = Mensagens.Formatar("LadoManter", branch), CurtoAtual = branch };
        if (am || Tem(Operacoes.Patch.AplicarPatch.MarcaDoConflito))
        {
            var assunto = PrimeiraLinha(Path.Combine(pastaGit, am ? Path.Combine("rebase-apply", "msg") : Operacoes.Patch.AplicarPatch.MarcaDoConflito));
            return lados with
            {
                Operacao = am ? "git am" : "patch",
                TituloEntrando = "Patch",
                UsarEntrando = Mensagens.Ler("LadoUsarDoPatch"),
                CurtoEntrando = "patch",
                DetalheEntrando = (assunto is { Length: > 0 } ? assunto + " " : "") + Mensagens.Ler("LadoPatchAplicado"),
            };
        }
        if (Tem("CHERRY_PICK_HEAD"))
            return lados with { Operacao = "cherry-pick", RevisaoEntrando = "CHERRY_PICK_HEAD", DetalheEntrando = await Commit("CHERRY_PICK_HEAD") + Mensagens.Ler("LadoSendoAplicado") };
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
                RevisaoEntrando = "MERGE_HEAD",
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

/// <summary>Revisão para o blame e o histórico do arquivo num lado do conflito; sem revisão, <see cref="Motivo"/> diz por quê.</summary>
public sealed record ConsultaDoLado(string? Revisao, string? Motivo)
{
    public bool Disponivel => Revisao is not null;
}
