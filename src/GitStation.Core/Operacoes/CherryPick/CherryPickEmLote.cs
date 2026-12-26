namespace GitStation.Core.Operacoes.CherryPick;

/// <param name="Planos">Vêm de <see cref="PreparadorDeCherryPick"/>.</param>
/// <param name="Destino">Vazio aplica no HEAD atual; um nome de branch faz checkout antes da aplicação.</param>
public sealed record OpcoesDeCherryPick(IReadOnlyList<PlanoDeCherryPick> Planos, string Destino = "");

public sealed record ResultadoDeCherryPick(int Aplicados, int Pulados, int NaoExecutados);

/// <summary>Aplica os planos, projeto a projeto. Abortar num conflito para o lote inteiro.</summary>
public sealed class CherryPickEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, AplicadorDeCommit aplicador)
    : OperacaoEmLote<OpcoesDeCherryPick, ResultadoDeCherryPick>(projetos, dialogos, progresso)
{
    public override string Id => "git.cherry-pick";

    public override string Nome => "Cherry-pick";

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeCherryPick opcoes) => [.. opcoes.Planos.Select(p => p.Projeto)];

    protected override async Task<Erro?> ValidarAsync(OpcoesDeCherryPick opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Validar(opcoes, alvo) ?? await aplicador.ConferirGitAsync(cancelar);

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDeCherryPick opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var detalhes = opcoes.Planos.Select(p => p.Falha is null ? Mensagens.Formatar("CherryPickPlano", p.Projeto.Nome, Plural.De(p.Commits.Count, "Commits"), p.Destino) : $"{p.Projeto.Nome}: {p.Falha}");
        var total = opcoes.Planos.Sum(p => p.Commits.Count);
        return Task.FromResult<Previa?>(new Previa("Cherry-pick", Mensagens.Formatar("CherryPickPergunta", Plural.De(total, "Commits")), [.. detalhes]));
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeCherryPick>> ExecutarEmProjeto(Projeto projeto, OpcoesDeCherryPick opcoes, CancellationToken cancelar)
    {
        var plano = opcoes.Planos.First(p => p.Projeto.Caminho == projeto.Caminho);
        if (plano.Falha is not null) return ResultadoDoProjeto<ResultadoDeCherryPick>.Falha(plano.Falha);
        if (plano.Commits.Count == 0) return ResultadoDoProjeto<ResultadoDeCherryPick>.Aviso(Mensagens.Ler("CherryPickNenhum"));

        var destino = opcoes.Destino.Trim();
        if (destino.Length == 0 && plano.HeadDestacado is { } esperado &&
            await consultas.HeadDestacadoAsync(projeto.Caminho, cancelar) != esperado)
            return ResultadoDoProjeto<ResultadoDeCherryPick>.Falha(Mensagens.Ler("CherryPickHeadMudou"));
        if (destino.Length > 0 && !await TrocarParaDestinoAsync(projeto.Caminho, destino, cancelar))
            return ResultadoDoProjeto<ResultadoDeCherryPick>.Falha(new Erro(Mensagens.Formatar("CherryPickFalhouCheckout", destino), null, Mensagens.Ler("CheckoutVerifique")));

        return await AplicarAsync(projeto, plano, cancelar);
    }

    protected override Task<ConclusaoDoLote<ResultadoDeCherryPick>> ConcluirAsync(
        OpcoesDeCherryPick opcoes, IReadOnlyList<ItemDoLote<ResultadoDeCherryPick>> itens, bool interrompido, CancellationToken cancelar) =>
        Task.FromResult(new ConclusaoDoLote<ResultadoDeCherryPick>
        {
            Observacoes = itens.Any(i => i.Resultado.Dados?.Aplicados > 0)
                ? [new(Mensagens.Ler("CherryPickSoLocal")), .. AvisosDeDetached(opcoes, itens)]
                : [],
        });

    static IEnumerable<ObservacaoDoLote> AvisosDeDetached(OpcoesDeCherryPick opcoes, IReadOnlyList<ItemDoLote<ResultadoDeCherryPick>> itens)
    {
        if (!string.IsNullOrWhiteSpace(opcoes.Destino)) return [];
        var destacados = opcoes.Planos.Where(p => p.HeadDestacado is not null).Select(p => p.Projeto.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return itens.Where(i => i.Resultado.Dados?.Aplicados > 0 && destacados.Contains(i.Projeto.Caminho))
            .Select(i => new ObservacaoDoLote(Mensagens.Formatar("CherryPickDetachedSoLocal", i.Projeto.Nome)));
    }

    async Task<ResultadoDoProjeto<ResultadoDeCherryPick>> AplicarAsync(Projeto projeto, PlanoDeCherryPick plano, CancellationToken cancelar)
    {
        int aplicados = 0, pulados = 0, naoExecutados = 0;
        var abortou = false;
        foreach (var commit in plano.Commits)
        {
            if (abortou)
            {
                naoExecutados++;
                continue;
            }

            var desfecho = await aplicador.AplicarAsync(projeto, commit, cancelar);
            if (desfecho == DesfechoDoCommit.Aplicado) aplicados++;
            else if (desfecho == DesfechoDoCommit.Pulado) pulados++;
            else (abortou, naoExecutados) = (true, naoExecutados + 1);
        }

        var texto = $"{Plural.De(aplicados, "Aplicados")}, {Plural.De(pulados, "Pulados")}, {Plural.De(naoExecutados, "NaoExecutados")}";
        var dados = new ResultadoDeCherryPick(aplicados, pulados, naoExecutados);
        if (naoExecutados > 0) return ResultadoDoProjeto<ResultadoDeCherryPick>.Falha(new Erro(texto), dados) with { InterromperLote = abortou };
        return pulados > 0 ? ResultadoDoProjeto<ResultadoDeCherryPick>.Aviso(texto, dados) : ResultadoDoProjeto<ResultadoDeCherryPick>.Ok(dados, texto);
    }

    async Task<bool> TrocarParaDestinoAsync(string repo, string destino, CancellationToken cancelar)
    {
        var alvo = await consultas.ResolverCheckoutAsync(repo, destino, cancelar);
        return alvo?.Tipo switch
        {
            TipoDeRef.BranchLocal => (await git.ExecutarAsync(Git.Em(repo).Comando("switch").Argumento(destino), cancelar)).EhOk,
            TipoDeRef.BranchEmOrigin => (await git.ExecutarAsync(Git.Em(repo).Comando("switch").Opcao("-c").Argumento(destino).Opcao("--track").Argumento(alvo.Ref), cancelar)).EhOk,
            _ => false,
        };
    }
}
