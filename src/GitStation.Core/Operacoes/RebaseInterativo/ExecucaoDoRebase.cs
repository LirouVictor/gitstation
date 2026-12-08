using System.Text;

namespace GitStation.Core.Operacoes.RebaseInterativo;

/// <summary>
/// Executa o plano acompanhando cada parada: Editar, Break, conflito e comando que falhou. Entre as paradas o usuário
/// continua, salva a edição no commit, pula ou aborta; o estado sempre vem do próprio git.
/// </summary>
public sealed class ExecucaoDoRebase(IGit git, ConsultasGit consultas, GitAvancado avancado)
{
    public async Task<Resultado<EstadoDoRebase>> IniciarAsync(string repo, PedidoDeRebase pedido, CancellationToken ct = default)
    {
        var plano = pedido.Previa.Plano;
        if (PlanoDeRebase.Validar(pedido.Passos, plano.Commits.Select(c => c.Hash), pedido.Previa.HashesDeFora) is { } invalido)
            return Resultado.Falha<EstadoDoRebase>(invalido);
        var atual = await avancado.PlanejarRebaseAsync(repo, plano.Base, ct);
        if (!atual.EhOk) return Resultado.Falha<EstadoDoRebase>(atual.Erro);
        if (atual.Valor.Head != plano.Head || atual.Valor.Branch != plano.Branch
            || !atual.Valor.Commits.Select(c => c.Hash).SequenceEqual(plano.Commits.Select(c => c.Hash), StringComparer.Ordinal))
            return Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("InterativoMudou"));
        if (await avancado.ValidarRepositorioAsync(repo, plano, rebase: true, ct) is { } erro)
            return Resultado.Falha<EstadoDoRebase>(erro);

        var backup = "";
        if (pedido.Opcoes.Backup)
        {
            var criado = await avancado.CriarBackupAsync(repo, plano, "rebase", ct);
            if (!criado.EhOk) return Resultado.Falha<EstadoDoRebase>(criado.Erro);
            backup = criado.Valor;
            if (pedido.Opcoes.EnviarBackupAoOrigin && await EnviarBackupAsync(repo, backup, ct) is { } naoEnviou)
                return Resultado.Falha<EstadoDoRebase>(naoEnviou);
        }

        var pasta = await PastaAsync(repo, ct);
        SessaoDoRebase.Apagar(pasta);
        Directory.CreateDirectory(pasta);
        var resultado = PlanoDeRebase.Montar(pedido.Passos, pedido.Previa.Mensagens, pedido.MensagensEditadas);
        var todo = Path.Combine(pasta, "plano.txt");
        await File.WriteAllLinesAsync(todo, SessaoDoRebase.Todo(pedido.Passos, resultado, pasta), new UTF8Encoding(false), ct);
        new SessaoDoRebase(plano.Branch, plano.Head, backup, pedido.Opcoes.EnviarBackupAoOrigin && backup.Length > 0,
            pedido.Previa.Commits, pedido.Passos).Gravar(pasta);

        var args = Git.Em(repo).ComEditorDeSequencia(GitAvancado.EditorDoArquivo(todo))
            .Config("rebase.updateRefs", "false").Config("rebase.abbreviateCommands", "false")
            .Comando("rebase").Opcao("--interactive").Opcao("--no-autostash").Opcao("--no-autosquash")
            .Opcao("--no-rebase-merges").Opcao("--no-fork-point").Opcao("--reapply-cherry-picks").Opcao("--keep-empty").Opcao("--empty=keep")
            .Argumento(plano.Base).ComTimeout(ConsultasGit.TempoLongo);
        var saida = await git.ExecutarBrutoAsync(args, ct);
        if (!await consultas.RebaseEmAndamentoAsync(repo, ct) && !saida.Sucesso)
        {
            SessaoDoRebase.Apagar(pasta);
            return Resultado.Falha<EstadoDoRebase>(new Erro(Mensagens.Ler("RebaseNaoComecou"), Saida(saida)));
        }
        return Resultado.Ok(await EstadoAsync(repo, Saida(saida), ct) ?? Vazio(SituacaoDoRebase.Concluido, backup));
    }

    /// <summary>Estado do rebase que o app começou neste repositório, ou null se não há nenhum.</summary>
    public async Task<EstadoDoRebase?> EstadoAsync(string repo, string detalhe = "", CancellationToken ct = default)
    {
        var pasta = await PastaAsync(repo, ct);
        if (SessaoDoRebase.Ler(pasta) is not { } sessao) return null;
        var total = sessao.Passos.Count(p => p.Acao != AcaoDoPasso.Drop);
        if (!await consultas.RebaseEmAndamentoAsync(repo, ct)) return await EncerradoAsync(repo, sessao, pasta, detalhe, ct);

        var feitos = await FeitosAsync(repo, ct);
        var visiveis = feitos.Count(l => !(l.Acao == AcaoDoPasso.Exec && SessaoDoRebase.EhEmenda(l.Argumento)) && l.Acao != AcaoDoPasso.Drop);
        var ultimo = feitos.LastOrDefault();
        var passo = ultimo is null ? null : Passo(ultimo, sessao);
        var conflitos = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("diff").Opcao("--name-only").Opcao("--diff-filter=U"), ct)).Linhas();
        var situacao = conflitos.Count > 0 ? SituacaoDoRebase.Conflito : ultimo?.Acao switch
        {
            AcaoDoPasso.Edit => SituacaoDoRebase.Editar,
            AcaoDoPasso.Break => SituacaoDoRebase.Break,
            AcaoDoPasso.Exec when !SessaoDoRebase.EhEmenda(ultimo.Argumento) => SituacaoDoRebase.ComandoFalhou,
            _ => SituacaoDoRebase.Parado,
        };
        return new(situacao, Math.Min(visiveis, total), total, passo, conflitos, detalhe, sessao.Backup);
    }

    /// <summary>Plano do rebase que o app começou neste repositório e que ainda não terminou, ou null.</summary>
    public async Task<PlanoEmAndamento?> EmAndamentoAsync(string repo, CancellationToken ct = default)
    {
        if (SessaoDoRebase.Ler(await PastaAsync(repo, ct)) is not { } sessao || !await consultas.RebaseEmAndamentoAsync(repo, ct)) return null;
        return new(sessao.Branch, sessao.Commits, sessao.Passos);
    }

    public async Task<Resultado<EstadoDoRebase>> ContinuarAsync(string repo, CancellationToken ct = default)
    {
        if (await EstadoAsync(repo, "", ct) is not { } estado) return Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("RebaseNenhumDoApp"));
        if (estado.Terminou) return Resultado.Ok(estado);
        if (estado.Situacao == SituacaoDoRebase.Conflito) return Resultado.Ok(estado with { Detalhe = Mensagens.Ler("AindaHaConflitos") });
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Config("rebase.abbreviateCommands", "false").Comando("rebase").Opcao("--continue")
            .ComTimeout(ConsultasGit.TempoLongo), ct);
        // Resolução que deixou o commit sem mudanças: o conteúdo já está na base e o passo sai.
        if (!saida.Sucesso && await consultas.RebaseEmAndamentoAsync(repo, ct) && !await consultas.TemConflitoAsync(repo, ct)
            && await consultas.IndiceVazioAsync(repo, ct) && estado.Situacao == SituacaoDoRebase.Parado)
            saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rebase").Opcao("--skip").ComTimeout(ConsultasGit.TempoLongo), ct);
        return Resultado.Ok(await EstadoAsync(repo, saida.Sucesso ? "" : Saida(saida), ct) ?? estado);
    }

    /// <summary>Parado em Editar: as alterações dos arquivos rastreados entram no próprio commit e o rebase segue.</summary>
    public async Task<Resultado<EstadoDoRebase>> SalvarEdicaoAsync(string repo, CancellationToken ct = default)
    {
        if (await EstadoAsync(repo, "", ct) is not { Situacao: SituacaoDoRebase.Editar })
            return Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("RebaseNaoEstaEmEditar"));
        var adicionar = await git.ExecutarAsync(Git.Em(repo).Comando("add").Opcao("-u"), ct);
        if (!adicionar.EhOk) return Resultado.Falha<EstadoDoRebase>(adicionar.Erro);
        return await RefazerCommitDaEdicaoAsync(repo, ct) is { } erro ? Resultado.Falha<EstadoDoRebase>(erro) : await ContinuarAsync(repo, ct);
    }

    /// <summary>
    /// Parado em Editar: tira o commit do HEAD e deixa as mudanças dele preparadas, para a tela mostrar o diff do commit
    /// contra o pai, editável na pasta. Salvar ou seguir refaz o commit com a mesma mensagem e autor.
    /// </summary>
    public async Task<Resultado<EstadoDoRebase>> PrepararEdicaoAsync(string repo, CancellationToken ct = default)
    {
        if (await EstadoAsync(repo, "", ct) is not { Situacao: SituacaoDoRebase.Editar } estado)
            return Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("RebaseNaoEstaEmEditar"));
        var parado = await CommitParadoAsync(repo, ct);
        if (parado.Length > 0 && await LerHeadAsync(repo, ct) == parado)
        {
            var reset = await git.ExecutarAsync(Git.Em(repo).Comando("reset").Opcao("--soft").Argumento("HEAD^"), ct);
            if (!reset.EhOk) return Resultado.Falha<EstadoDoRebase>(reset.Erro);
        }
        return Resultado.Ok(estado);
    }

    async Task<Erro?> RefazerCommitDaEdicaoAsync(string repo, CancellationToken ct)
    {
        var parado = await CommitParadoAsync(repo, ct);
        var preparado = parado.Length > 0 && await LerHeadAsync(repo, ct) != parado
            && await consultas.EhAncestralAsync(repo, "HEAD", parado, ct);
        var commit = Git.Em(repo).Comando("commit").Opcao("--no-verify").Opcao("--allow-empty");
        if (preparado) commit = commit.Opcao("--reuse-message=" + parado);
        else if (!(await git.ExecutarBrutoAsync(Git.Em(repo).Comando("diff").Opcao("--cached").Opcao("--quiet"), ct)).Sucesso)
            commit = commit.Opcao("--amend").Opcao("--no-edit");
        else return null;
        var feito = await git.ExecutarAsync(commit, ct);
        return feito.EhOk ? null : feito.Erro;
    }

    async Task<string> CommitParadoAsync(string repo, CancellationToken ct)
    {
        var caminho = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento("rebase-merge/amend"), ct))
            .PrimeiraLinha().Trim();
        var arquivo = caminho.Length > 0 ? Path.GetFullPath(caminho, repo) : "";
        return arquivo.Length > 0 && File.Exists(arquivo) ? (await File.ReadAllTextAsync(arquivo, ct)).Trim() : "";
    }

    async Task<string> LerHeadAsync(string repo, CancellationToken ct) =>
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Argumento("HEAD"), ct)).PrimeiraLinha().Trim();

    /// <summary>
    /// No conflito, deixa o commit de fora. Em Editar, segue com o commit como estava (as edições que ainda não foram salvas
    /// ficam na pasta e o git pede para resolvê-las).
    /// </summary>
    public async Task<Resultado<EstadoDoRebase>> PularAsync(string repo, CancellationToken ct = default)
    {
        if (await EstadoAsync(repo, "", ct) is not { Terminou: false } atual)
            return Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("RebaseNenhumDoApp"));
        if (atual.Situacao == SituacaoDoRebase.Editar)
            return await RefazerCommitDaEdicaoAsync(repo, ct) is { } erro ? Resultado.Falha<EstadoDoRebase>(erro) : await ContinuarAsync(repo, ct);
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Config("rebase.abbreviateCommands", "false").Comando("rebase").Opcao("--skip")
            .ComTimeout(ConsultasGit.TempoLongo), ct);
        return await EstadoAsync(repo, saida.Sucesso ? "" : Saida(saida), ct) is { } estado
            ? Resultado.Ok(estado) : Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("RebaseNenhumDoApp"));
    }

    /// <summary>Volta a branch para onde estava. O backup local sai, porque a própria branch voltou ao mesmo commit.</summary>
    public async Task<Resultado<EstadoDoRebase>> AbortarAsync(string repo, CancellationToken ct = default)
    {
        var pasta = await PastaAsync(repo, ct);
        if (SessaoDoRebase.Ler(pasta) is not { } sessao) return Resultado.Falha<EstadoDoRebase>(Mensagens.Ler("RebaseNenhumDoApp"));
        if (await consultas.RebaseEmAndamentoAsync(repo, ct))
        {
            var abortou = await git.ExecutarAsync(Git.Em(repo).Comando("rebase").Opcao("--abort"), ct);
            if (!abortou.EhOk) return Resultado.Falha<EstadoDoRebase>(abortou.Erro);
        }
        SessaoDoRebase.Apagar(pasta);
        var detalhe = Mensagens.Ler("BranchVoltou");
        if (sessao.Backup.Length > 0 && !sessao.BackupNoOrigin)
        {
            // Com o commit esperado, o git recusa se o backup andou desde que foi criado.
            var apagou = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("update-ref").Opcao("--no-deref").Opcao("-d")
                .Caminhos(["refs/heads/" + sessao.Backup, sessao.HeadOriginal]), ct);
            if (!apagou.Sucesso) detalhe += " " + Mensagens.Formatar("RebaseBackupFicou", sessao.Backup);
        }
        else if (sessao.Backup.Length > 0) detalhe += " " + Mensagens.Formatar("RebaseBackupFicou", sessao.Backup);
        return Resultado.Ok(Vazio(SituacaoDoRebase.Abortado, sessao.BackupNoOrigin ? sessao.Backup : "") with { Detalhe = detalhe });
    }

    async Task<EstadoDoRebase> EncerradoAsync(string repo, SessaoDoRebase sessao, string pasta, string detalhe, CancellationToken ct)
    {
        SessaoDoRebase.Apagar(pasta);
        // Abortado por fora ou concluído: só o reflog diz. O HEAD não basta, porque um plano que não muda nada volta ao mesmo commit.
        var reflog = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("reflog").Opcao("-1").Opcao("--format=%gs").Argumento("HEAD"), ct))
            .PrimeiraLinha().Trim();
        var branch = await consultas.BranchAtualAsync(repo, ct);
        var concluido = branch == sessao.Branch && !reflog.StartsWith("rebase (abort)", StringComparison.Ordinal);
        var total = sessao.Passos.Count(p => p.Acao != AcaoDoPasso.Drop);
        var texto = concluido && sessao.Backup.Length > 0 ? Mensagens.Formatar("RebaseConcluidoComBackup", sessao.Backup) : detalhe;
        return new(concluido ? SituacaoDoRebase.Concluido : SituacaoDoRebase.Abortado, concluido ? total : 0, total, null, [], texto, sessao.Backup);
    }

    async Task<string?> EnviarBackupAsync(string repo, string backup, CancellationToken ct)
    {
        var url = await DestinoRemoto.LerUrlDePushAsync(git, repo, "origin", ct);
        if (!url.EhOk) return Mensagens.Formatar("RebaseBackupNaoEnviado", backup);
        var destino = await DestinoRemoto.ComandoPushAsync(git, repo, "origin", url.Valor, ct);
        if (!destino.EhOk) return Mensagens.Formatar("RebaseBackupNaoEnviado", backup);
        var args = destino.Valor.Args.Opcao($"--force-with-lease=refs/heads/{backup}:")
            .Caminhos([destino.Valor.Nome, $"refs/heads/{backup}:refs/heads/{backup}"]);
        return (await git.ExecutarBrutoAsync(args, ct)).Sucesso ? null : Mensagens.Formatar("RebaseBackupNaoEnviado", backup);
    }

    async Task<List<Feito>> FeitosAsync(string repo, CancellationToken ct)
    {
        var caminho = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento("rebase-merge/done"), ct))
            .PrimeiraLinha().Trim();
        var arquivo = Path.GetFullPath(caminho, repo);
        if (caminho.Length == 0 || !File.Exists(arquivo)) return [];
        var feitos = new List<Feito>();
        foreach (var linha in await File.ReadAllLinesAsync(arquivo, ct))
        {
            var partes = linha.Trim().Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length == 0 || partes[0].StartsWith('#') || !TextoDoPlano.Acoes.TryGetValue(partes[0], out var acao)) continue;
            feitos.Add(new(acao, partes.Length > 1 ? partes[1].Trim() : ""));
        }
        return feitos;
    }

    static PassoDoPlano? Passo(Feito feito, SessaoDoRebase sessao) => feito.Acao switch
    {
        AcaoDoPasso.Break => new(AcaoDoPasso.Break),
        AcaoDoPasso.Exec => sessao.Passos.FirstOrDefault(p => p.Acao == AcaoDoPasso.Exec && p.Comando == feito.Argumento)
            ?? new(AcaoDoPasso.Exec, Comando: feito.Argumento),
        _ => sessao.Passos.FirstOrDefault(p => p.EhCommit && feito.Argumento.Split(' ')[0] is { Length: >= 4 } h
            && p.Hash.StartsWith(h, StringComparison.OrdinalIgnoreCase)),
    };

    async Task<string> PastaAsync(string repo, CancellationToken ct)
    {
        var caminho = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento(SessaoDoRebase.Pasta), ct))
            .PrimeiraLinha().Trim();
        return Path.GetFullPath(caminho.Length > 0 ? caminho : Path.Combine(".git", SessaoDoRebase.Pasta), repo);
    }

    sealed record Feito(AcaoDoPasso Acao, string Argumento);

    static EstadoDoRebase Vazio(SituacaoDoRebase situacao, string backup) => new(situacao, 0, 0, null, [], "", backup);

    static string Saida(SaidaProcesso saida) => string.Join("\n", new[] { saida.TextoErro.Trim(), saida.Texto.Trim() }.Where(t => t.Length > 0));
}
