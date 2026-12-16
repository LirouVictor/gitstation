using GitStation.Core.Operacoes.Tags;

namespace GitStation.Core.Operacoes.Fetch;

/// <param name="Prune">Remove referências a branches que sumiram do remoto.</param>
/// <param name="Tags">Também baixa as tags, num comando separado: junto com --prune, apagaria as tags locais que não existem no origin.</param>
public sealed record OpcoesDeFetch(bool Prune = true, bool Tags = false);

/// <param name="TrouxeNovidades">Falso quando o projeto já estava atualizado.</param>
public sealed record ResultadoDeFetch(bool TrouxeNovidades);

/// <summary>
/// OPERAÇÃO MODELO: só o que é específico do Fetch. Validação, confirmação, progresso, parada,
/// tratamento de exceção e resumo vêm de <see cref="OperacaoEmLote{TOpcoes,TResultado}"/>.
/// </summary>
public sealed class FetchEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git)
    : OperacaoEmLote<OpcoesDeFetch, ResultadoDeFetch>(projetos, dialogos, progresso)
{
    public override string Id => "git.fetch";

    public override string Nome => "Fetch";

    public override int Paralelismo => EmParalelo.LimiteDeRede;

    /// <summary>Worktrees compartilham as refs do repositório: um fetch por repositório basta (o primeiro marcado de cada um).</summary>
    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeFetch opcoes) =>
        [.. base.ProjetosAlvo(opcoes).DistinctBy(p => p.Repositorio, StringComparer.OrdinalIgnoreCase)];

    protected override Task<IReadOnlyList<string>> ServidoresAsync(Projeto projeto, OpcoesDeFetch opcoes, CancellationToken cancelar) =>
        ServidoresDoProjeto.LerAsync(git, projeto.Caminho, remoto: null, cancelar);

    readonly TagsDoOrigin _tags = new(git);

    protected override async Task<ResultadoDoProjeto<ResultadoDeFetch>> ExecutarEmProjeto(
        Projeto projeto, OpcoesDeFetch opcoes, CancellationToken cancelar)
    {
        var remotos = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("remote"), cancelar);
        if (!remotos.EhOk) return ResultadoDoProjeto<ResultadoDeFetch>.Falha(remotos.Erro);
        if (remotos.Valor.Texto.Trim().Length == 0)
            return ResultadoDoProjeto<ResultadoDeFetch>.Aviso(Mensagens.Ler("FetchSemRemoto")) with { Acao = AcaoDoResultado.ConfigurarRemoto };

        var args = Git.Em(projeto.Caminho).Comando("fetch").Opcao("--all");
        if (opcoes.Prune) args = args.Opcao("--prune");

        var fetch = await git.ExecutarAsync(args.ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (!fetch.EhOk) return ResultadoDoProjeto<ResultadoDeFetch>.Falha(fetch.Erro);

        // o git escreve o que baixou no stderr; sem texto, já estava atualizado
        var novidades = fetch.Valor.TextoErro.Trim().Length > 0 || fetch.Valor.Texto.Trim().Length > 0;
        if (opcoes.Tags)
        {
            var argsDeTags = Git.Em(projeto.Caminho).Comando("fetch").Opcao("--all").Opcao("--tags").ComTimeout(ConsultasGit.TempoLongo);
            var tags = await git.ExecutarBrutoAsync(argsDeTags, cancelar);
            if (!tags.Sucesso)
            {
                // Tag local em outro commit que a do origin: o git recusa só ela e baixa o resto; vira aviso, não falha.
                var recusadas = TagsDoOrigin.Recusadas(tags.TextoErro);
                return recusadas.Count == 0 || tags.Cancelado || tags.Expirou
                    ? ResultadoDoProjeto<ResultadoDeFetch>.Falha(GitErros.Classificar(argsDeTags, tags))
                    : ResultadoDoProjeto<ResultadoDeFetch>.Aviso(await DescreverDivergentesAsync(projeto.Caminho, recusadas, cancelar), new(true));
            }
        }

        return ResultadoDoProjeto<ResultadoDeFetch>.Ok(new(novidades), Mensagens.Ler(novidades ? "FetchAtualizado" : "FetchJaAtualizado"));
    }

    async Task<string> DescreverDivergentesAsync(string repo, IReadOnlyList<string> recusadas, CancellationToken cancelar)
    {
        var lista = await _tags.ListarAsync(repo, recusadas, cancelar);
        IReadOnlyList<string> linhas = lista.EhOk && lista.Valor.Count > 0 ? [.. lista.Valor.Select(t => t.Descrever())] : recusadas;
        return Mensagens.Formatar("FetchTagsDivergentes", Plural.De(linhas.Count, "TagsDivergentes"), string.Join("; ", linhas));
    }
}
