namespace GitStation.Core.Operacoes.Tags;

/// <summary>Uma tag divergente de um projeto, como estava na prévia.</summary>
public sealed record TagDoProjeto(Projeto Projeto, TagDivergente Tag)
{
    public string Chave => Projeto.Caminho + "\n" + Tag.Nome;
}

/// <param name="Itens">Todas as divergentes que a prévia mostrou.</param>
/// <param name="Avisos">Projetos que não deu para consultar (sem origin, sem rede).</param>
public sealed record PreviaDeTags(IReadOnlyList<TagDoProjeto> Itens, IReadOnlyList<string> Avisos);

/// <param name="Previa">O que o usuário viu; cada tag é conferida de novo antes de mudar.</param>
/// <param name="Selecionadas">Chaves (<see cref="TagDoProjeto.Chave"/>) das tags marcadas.</param>
/// <param name="EnviarBackup">Manda o backup ao origin; por padrão ele fica só neste computador.</param>
public sealed record OpcoesDeAtualizarTags(IReadOnlyList<TagDoProjeto> Previa, IReadOnlyList<string> Selecionadas, bool EnviarBackup = false);

public sealed record ResultadoDeAtualizarTags(int Atualizadas, IReadOnlyList<string> Backups);

/// <summary>
/// "Atualizar tags divergentes": leva as tags locais marcadas para o commit do origin, uma por vez
/// (<c>git fetch origin tag &lt;nome&gt; --no-tags --force</c>), nunca todas de uma vez, com backup local de cada uma.
/// </summary>
public sealed class AtualizarTagsEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git)
    : OperacaoEmLote<OpcoesDeAtualizarTags, ResultadoDeAtualizarTags>(projetos, dialogos, progresso)
{
    readonly TagsDoOrigin _tags = new(git);

    public override string Id => "git.tags-divergentes";

    public override string Nome => Mensagens.Ler("TagsDivergentesNome");

    public override bool Destrutiva => true;

    public async Task<PreviaDeTags> ListarAsync(IEnumerable<Projeto> alvo, CancellationToken cancelar = default)
    {
        var (itens, avisos) = (new List<TagDoProjeto>(), new List<string>());
        foreach (var projeto in alvo)
        {
            if (!ConsultasGit.EhRepositorio(projeto.Caminho)) { avisos.Add(Mensagens.Formatar("PastaDoProjetoNaoEncontrada", projeto.Nome)); continue; }
            var lista = await _tags.ListarAsync(projeto.Caminho, null, cancelar);
            if (lista.EhOk) itens.AddRange(lista.Valor.Select(t => new TagDoProjeto(projeto, t)));
            else avisos.Add($"{projeto.Nome}: {lista.Erro.Causa}");
        }

        return new(itens, avisos);
    }

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeAtualizarTags opcoes)
    {
        var marcadas = opcoes.Selecionadas.ToHashSet(StringComparer.Ordinal);
        var caminhos = opcoes.Previa.Where(i => marcadas.Contains(i.Chave)).Select(i => i.Projeto.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. opcoes.Previa.Select(i => i.Projeto).DistinctBy(p => p.Caminho, StringComparer.OrdinalIgnoreCase).Where(p => caminhos.Contains(p.Caminho))];
    }

    protected override Erro? Validar(OpcoesDeAtualizarTags opcoes, IReadOnlyList<Projeto> alvo) =>
        alvo.Count == 0 ? new Erro(Mensagens.Ler("TagsDivergentesNenhumaMarcada")) : null;

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDeAtualizarTags opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var marcadas = opcoes.Selecionadas.ToHashSet(StringComparer.Ordinal);
        var itens = opcoes.Previa.Where(i => marcadas.Contains(i.Chave)).ToArray();
        return Task.FromResult<Previa?>(new Previa(Nome,
            Mensagens.Formatar("TagsDivergentesPergunta", Plural.De(itens.Length, "TagsDivergentes"),
                Mensagens.Ler(opcoes.EnviarBackup ? "TagsDivergentesBackupNoOrigin" : "TagsDivergentesBackupLocal")),
            [.. itens.Select(i => $"{i.Projeto.Nome}: {i.Tag.Descrever()}")]) { Destrutiva = true });
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeAtualizarTags>> ExecutarEmProjeto(Projeto projeto, OpcoesDeAtualizarTags opcoes, CancellationToken cancelar)
    {
        var marcadas = opcoes.Selecionadas.ToHashSet(StringComparer.Ordinal);
        var itens = opcoes.Previa.Where(i => i.Projeto.Caminho == projeto.Caminho && marcadas.Contains(i.Chave)).ToArray();
        var (backups, partes, falhas, backupFicou) = (new List<string>(), new List<string>(), 0, false);
        var data = DateTime.Now;
        foreach (var item in itens)
        {
            var r = await _tags.AtualizarAsync(projeto.Caminho, item.Tag, opcoes.EnviarBackup, data, cancelar);
            if (!r.EhOk)
            {
                falhas++;
                partes.Add($"{item.Tag.Nome}: {r.Erro.Causa}" + (r.Erro.AcaoSugerida is { } acao ? $" ({acao})" : ""));
                continue;
            }

            backups.Add(r.Valor.Backup);
            backupFicou |= r.Valor.Aviso is not null;
            partes.Add(Mensagens.Formatar("TagAtualizadaComBackup", item.Tag.Nome, item.Tag.Origin.Curto, r.Valor.Backup) + (r.Valor.Aviso is { } aviso ? $" - {aviso}" : ""));
        }

        var dados = new ResultadoDeAtualizarTags(itens.Length - falhas, backups);
        var texto = string.Join("; ", partes);
        if (falhas > 0) return ResultadoDoProjeto<ResultadoDeAtualizarTags>.Falha(texto, null, Mensagens.Ler("VejaASaida")) with { Dados = dados };
        return backupFicou
            ? ResultadoDoProjeto<ResultadoDeAtualizarTags>.Aviso(texto, dados)
            : ResultadoDoProjeto<ResultadoDeAtualizarTags>.Ok(dados, texto);
    }
}
