using GitStation.Core.Diff;

namespace GitStation.Core.Operacoes.Stash;

/// <param name="Hash">Identifica o stash mesmo quando a lista se reordena.</param>
public sealed record EntradaDeStash(Projeto Projeto, string Ref, string Hash, string Data, string Mensagem)
{
    public long? InstanteUnix { get; init; }
}

/// <param name="Manter">Apply: aplica sem tirar da lista.</param>
public sealed record OpcoesDeStashPop(IReadOnlyList<EntradaDeStash> Itens, bool Manter = false)
{
    public Func<Projeto, Task>? AbrirConflitosAsync { get; init; }
}

public sealed record ResultadoDeStashPop(int Aplicados, int Total);

/// <summary>Aplica os stashes escolhidos, projeto a projeto; no primeiro conflito para aquele projeto e o restante fica na lista.</summary>
public sealed class StashPopEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git)
    : OperacaoEmLote<OpcoesDeStashPop, ResultadoDeStashPop>(projetos, dialogos, progresso)
{
    public override string Id => "git.stash-pop";

    public override string Nome => Mensagens.Ler("StashPopNome");

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeStashPop opcoes) =>
        [.. opcoes.Itens.Select(i => i.Projeto).DistinctBy(p => p.Caminho)];

    public Task<Resultado<IReadOnlyList<ArquivoAlterado>>> VerArquivosAsync(EntradaDeStash entrada, CancellationToken cancelar = default) =>
        ServicoDiff.ListarStashAsync(git, entrada.Projeto.Caminho, entrada.Hash, cancelar);

    public async Task<Resultado<Nada>> ExcluirAsync(EntradaDeStash entrada, CancellationToken cancelar = default)
    {
        var repo = entrada.Projeto.Caminho;
        var lista = await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("list").Opcao("--format=%H"), cancelar);
        if (!lista.EhOk) return Resultado.Falha<Nada>(lista.Erro);
        var posicoes = lista.Valor.Linhas().Select((hash, i) => (hash, i)).Where(p => p.hash == entrada.Hash).ToArray();
        if (posicoes.Length != 1) return Resultado.Falha<Nada>(Mensagens.Ler("StashSumiu"));

        var seletor = $"stash@{{{posicoes[0].i}}}";
        var atual = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Argumento(seletor), cancelar);
        if (!atual.EhOk || atual.Valor.Texto.Trim() != entrada.Hash)
            return Resultado.Falha<Nada>(Mensagens.Ler("StashPosicaoMudou"));
        return (await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("drop").Argumento(seletor), cancelar)).Mapear(_ => new Nada());
    }

    /// <summary>Do mais antigo para o mais novo em cada projeto.</summary>
    public async Task<IReadOnlyList<EntradaDeStash>> ListarAsync(IEnumerable<Projeto> alvo, CancellationToken cancelar = default)
        => (await LerListaAsync(alvo.Where(p => ConsultasGit.EhRepositorio(p.Caminho)), exigirSucesso: false, cancelar)).Valor;

    public Task<Resultado<IReadOnlyList<EntradaDeStash>>> AtualizarListaAsync(IEnumerable<Projeto> alvo, CancellationToken cancelar = default) =>
        LerListaAsync(alvo, exigirSucesso: true, cancelar);

    async Task<Resultado<IReadOnlyList<EntradaDeStash>>> LerListaAsync(IEnumerable<Projeto> alvo, bool exigirSucesso, CancellationToken cancelar)
    {
        var entradas = new List<EntradaDeStash>();
        foreach (var projeto in alvo)
        {
            var args = Git.Em(projeto.Caminho).Comando("stash").Argumento("list").Opcao("--date=format:%d/%m/%y %H:%M").Opcao("--format=%gd%x1f%H%x1f%cd%x1f%ct%x1f%gs");
            var lista = await git.ExecutarAsync(args, cancelar);
            if (!lista.EhOk)
            {
                if (exigirSucesso) return Resultado.Falha<IReadOnlyList<EntradaDeStash>>(Mensagens.Formatar("NaoConsultou", projeto.Nome), lista.Erro.ToString());
                continue;
            }
            foreach (var linha in lista.Valor.Linhas())
            {
                if (linha.Split('\x1f', 5) is not { Length: 5 } p) continue;
                entradas.Add(new(projeto, p[0], p[1], p[2], p[4])
                {
                    InstanteUnix = long.TryParse(p[3], System.Globalization.CultureInfo.InvariantCulture, out var instante) ? instante : null,
                });
            }
        }

        entradas.Reverse();
        return Resultado.Ok<IReadOnlyList<EntradaDeStash>>(entradas);
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeStashPop>> ExecutarEmProjeto(Projeto projeto, OpcoesDeStashPop opcoes, CancellationToken cancelar)
    {
        var entradas = opcoes.Itens.Where(i => i.Projeto.Caminho == projeto.Caminho).ToList();
        var consultas = new ConsultasGit(git);
        if (await consultas.TemConflitoAsync(projeto.Caminho, cancelar))
        {
            if (opcoes.AbrirConflitosAsync is { } resolver) await resolver(projeto);
            return ResultadoDoProjeto<ResultadoDeStashPop>.Aviso(Mensagens.Ler("StashConflitoAnterior"), new(0, entradas.Count));
        }

        var aplicados = 0;
        foreach (var entrada in entradas)
        {
            if (!await AplicarAsync(projeto.Caminho, entrada.Hash, opcoes.Manter, cancelar))
            {
                if (opcoes.AbrirConflitosAsync is { } abrir && await consultas.TemConflitoAsync(projeto.Caminho, cancelar))
                {
                    await abrir(projeto);
                    var estado = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("ls-files").Opcao("-u"), cancelar);
                    if (estado.EhOk && estado.Valor.Texto.Length == 0)
                        return ResultadoDoProjeto<ResultadoDeStashPop>.Aviso(
                            Mensagens.Formatar("StashResolvido", entrada.Mensagem), new(aplicados + 1, entradas.Count));
                }
                return ResultadoDoProjeto<ResultadoDeStashPop>.Falha(
                    new Erro(Mensagens.Formatar("StashPopParcial", aplicados, Plural.De(entradas.Count, "Aplicados")), Mensagens.Formatar("StashPopConflito", entrada.Mensagem), Mensagens.Ler("ResolvaConflitos")),
                    new(aplicados, entradas.Count));
            }
            aplicados++;
        }

        return ResultadoDoProjeto<ResultadoDeStashPop>.Ok(new(aplicados, entradas.Count), Plural.De(aplicados, "StashesAplicados") + (opcoes.Manter ? Mensagens.Ler("StashMantidos") : ""));
    }

    async Task<bool> AplicarAsync(string repo, string hash, bool manter, CancellationToken cancelar)
    {
        if (!(await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("apply").Argumento(hash), cancelar)).EhOk) return false;
        if (manter) return true;

        var lista = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("stash").Argumento("list").Opcao("--format=%H"), cancelar)).Linhas();
        var indice = lista.ToList().FindIndex(h => h.Trim() == hash);
        if (indice >= 0) await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("drop").Argumento($"stash@{{{indice}}}"), cancelar);
        return true;
    }
}
