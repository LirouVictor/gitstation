namespace GitStation.Core.CherryPick;

public enum Retomada { Pronto, AindaConflito, Marcadores, Erro }

/// <summary>O que o usuário decide depois que a fila pausou num conflito ou erro.</summary>
public sealed class ControleDaFila(ServicoDaFila servico, IGit git, ConsultasGit consultas, BackupsDaFila backups)
{
    FilaDeCherryPick Fila => servico.Fila;

    /// <summary>
    /// "Já resolvi": confere que não há arquivo em conflito nem marcadores <c>&lt;&lt;&lt;&lt;&lt;&lt;&lt;</c>/<c>&gt;&gt;&gt;&gt;&gt;&gt;&gt;</c> e conclui com
    /// <c>--continue</c>. Se o cherry-pick já não está em andamento, vê se o usuário concluiu pelo git; senão o item volta a pendente.
    /// </summary>
    public async Task<(Retomada Resultado, string Mensagem)> RetomarAsync(bool ignorarMarcadores = false, CancellationToken cancelar = default)
    {
        if (Fila.ItemAtual is not { } item) return (Retomada.Pronto, "");
        var repo = item.Caminho;
        var ativo = await LerRefAsync(repo, "CHERRY_PICK_HEAD", cancelar);
        if (ativo.Length == 0) return await ConcluidoPorForaAsync(item, cancelar);
        if (!await EhDaFilaAsync(item, ativo, cancelar))
            return (Retomada.Erro, Mensagens.Ler("FilaNaoCorresponde"));

        var conflitos = await ArquivosEmConflitoAsync(repo, cancelar);
        if (conflitos.Count > 0)
        {
            item.Arquivos = [.. conflitos];
            servico.Salvar();
            return (Retomada.AindaConflito, Mensagens.Formatar("FilaAindaConflito", Plural.De(conflitos.Count, "ArquivosEmConflito"), Resumo(conflitos)));
        }

        if (!ignorarMarcadores && await ComMarcadoresAsync(repo, cancelar) is { Count: > 0 } marcados)
            return (Retomada.Marcadores, Mensagens.Formatar("FilaSobraramMarcadores", Resumo(marcados)));

        var continuar = await git.ExecutarAsync(Git.Em(repo).Config("core.editor", "true").Comando("cherry-pick").Opcao("--continue"), cancelar);
        if (continuar.EhOk)
        {
            item.HeadAplicado = await LerRefAsync(repo, "HEAD", cancelar);
            Concluir(item, EstadoDoItem.Aplicado, Mensagens.Ler("FilaAplicadoManual"));
            return (Retomada.Pronto, await BackupsSeConcluiuAsync());
        }

        if (await consultas.IndiceVazioAsync(repo, cancelar))
        {
            var pulou = await git.ExecutarAsync(Git.Em(repo).Comando("cherry-pick").Opcao("--skip"), cancelar);
            if (!pulou.EhOk) return (Retomada.Erro, Mensagens.Formatar("FilaNaoPulou", pulou.Erro.Causa));
            Concluir(item, EstadoDoItem.Pulado, Mensagens.Ler("FilaResultadoVazio"));
            return (Retomada.Pronto, await BackupsSeConcluiuAsync());
        }

        return (Retomada.Erro, Mensagens.Formatar("FilaNaoConcluiu", continuar.Erro.Causa));
    }

    /// <summary>Descarta o cherry-pick em andamento do item e segue.</summary>
    public async Task<string?> PularAsync(CancellationToken cancelar = default)
    {
        if (Fila.ItemAtual is not { Resolvido: false } item) return Mensagens.Ler("FilaSemItemAtivo");
        if (await EncerrarCherryPickAsync(item, "--skip", cancelar) is { } erro) return erro;
        Concluir(item, EstadoDoItem.Pulado, Mensagens.Ler("FilaPuladoPorVoce"));
        return await BackupsSeConcluiuAsync() is { Length: > 0 } relatorio ? relatorio : null;
    }

    // Continuar, pular e abortar funcionam em qualquer Git; aplicar de novo, não. Recusar antes preserva a resolução e a pausa.
    async Task<Erro?> RecusaParaReaplicarAsync(CancellationToken cancelar) => (await VersaoGit.LerAsync(git, cancelar)).ErroDoCherryPick;

    /// <summary>Item com erro volta a pendente. Se o git ficou em cherry-pick, ele é abortado para o item recomeçar limpo.</summary>
    public async Task<string?> TentarDeNovoAsync(CancellationToken cancelar = default)
    {
        if (Fila.ItemAtual is not { Resolvido: false } item) return Mensagens.Ler("FilaSemItemAtivo");
        if (await RecusaParaReaplicarAsync(cancelar) is { } recusa) return recusa.ToString();
        if (await EncerrarCherryPickAsync(item, "--abort", cancelar) is { } erro) return erro;
        (item.Estado, item.Detalhe, item.Arquivos) = (EstadoDoItem.Pendente, "", []);
        Fila.Estado = EstadoDaFila.Parada;
        servico.Salvar();
        return null;
    }

    /// <summary>
    /// Aborta o cherry-pick da fila e, se pedido, desfaz os commits de cada projeto quando o histórico e a pasta permitem.
    /// </summary>
    public async Task<IReadOnlyList<string>> AbortarAsync(bool restaurar, CancellationToken cancelar = default)
    {
        var relatorio = new List<string>();
        var falhouAbortar = false;
        foreach (var grupo in Fila.Itens.GroupBy(i => i.Caminho, StringComparer.OrdinalIgnoreCase))
        {
            var (mensagem, falhou) = await AbortarProjetoAsync(grupo.Key, grupo.First().Projeto, restaurar, cancelar);
            relatorio.Add(mensagem);
            falhouAbortar |= falhou;
        }

        if (!falhouAbortar)
        {
            foreach (var item in Fila.Itens.Where(i => !i.Resolvido)) (item.Estado, item.Arquivos) = (EstadoDoItem.Pendente, []);
            Fila.Estado = EstadoDaFila.Abortada;
        }
        else Fila.Estado = EstadoDaFila.Pausada;
        servico.Salvar();
        return relatorio;
    }

    async Task<(string Mensagem, bool FalhouAbortar)> AbortarProjetoAsync(string repo, string nome, bool restaurar, CancellationToken cancelar)
    {
        if (!ConsultasGit.EhRepositorio(repo)) return (Mensagens.Formatar("FilaPastaNaoEncontrada", nome), false);
        var partes = new List<string>();
        var ativo = await LerRefAsync(repo, "CHERRY_PICK_HEAD", cancelar);
        if (ativo.Length > 0)
        {
            var item = Fila.ItemAtual;
            if (item is null || !string.Equals(item.Caminho, repo, StringComparison.OrdinalIgnoreCase) || !await EhDaFilaAsync(item, ativo, cancelar))
                return (Mensagens.Formatar("FilaExternoPreservado", nome), false);
            var abortou = await git.ExecutarAsync(Git.Em(repo).Comando("cherry-pick").Opcao("--abort"), cancelar);
            if (!abortou.EhOk)
            {
                (item.Estado, item.Detalhe) = (EstadoDoItem.Erro, Mensagens.Formatar("FilaNaoAbortou", abortou.Erro.Causa));
                return ($"{nome}: {item.Detalhe}", true);
            }
            partes.Add(Mensagens.Ler("FilaAbortado"));
        }

        if (restaurar && Fila.HeadInicial.TryGetValue(repo, out var head)) partes.Add(await RestaurarAsync(repo, head, cancelar));
        return ($"{nome}: {(partes.Count > 0 ? string.Join("; ", partes) : Mensagens.Ler("FilaNadaADesfazer"))}", false);
    }

    async Task<string> RestaurarAsync(string repo, string head, CancellationToken cancelar)
    {
        var atual = await consultas.BranchAtualAsync(repo, cancelar);
        var hoje = await LerRefAsync(repo, "HEAD", cancelar);
        if (atual != Fila.Destino) return Mensagens.Formatar("FilaNaoRestauradoBranch", Fila.Destino);
        if (head.Length == 0 || hoje.Length == 0) return Mensagens.Ler("FilaNaoRestauradoHead");
        if (hoje == head) return Mensagens.Ler("FilaJaNoHeadInicial");
        var aplicados = Fila.Itens.Where(i => string.Equals(i.Caminho, repo, StringComparison.OrdinalIgnoreCase) && i.Estado == EstadoDoItem.Aplicado).ToList();
        if (!await SoCommitsDaFilaAsync(repo, head, hoje, aplicados, cancelar))
            return Mensagens.Ler("FilaNaoRestauradoExternos");
        if ((await consultas.OperacaoEmAndamentoAsync(repo, cancelar)).Length > 0 ||
            await consultas.RefVerificaAsync(repo, "REVERT_HEAD", cancelar))
            return Mensagens.Ler("FilaNaoRestauradoOperacao");
        var status = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("status").Opcao("--porcelain").Opcao("--untracked-files=all").Opcao("--ignore-submodules=none"), cancelar);
        if (!status.Sucesso || status.Texto.Length > 0) return Mensagens.Ler("FilaNaoRestauradoAlteracoes");
        if (await ArquivosIgnoradosEmRiscoAsync(repo, hoje, head, cancelar))
            return Mensagens.Ler("FilaNaoRestauradoIgnorados");
        if (await LerRefAsync(repo, "HEAD", cancelar) != hoje || await consultas.BranchAtualAsync(repo, cancelar) != atual)
            return Mensagens.Ler("FilaNaoRestauradoMudou");
        if (!(await git.ExecutarAsync(Git.Em(repo).Comando("reset").Opcao("--keep").Argumento(head), cancelar)).EhOk) return Mensagens.Ler("FilaNaoRestaurou");

        foreach (var item in aplicados)
            (item.Estado, item.Detalhe) = (EstadoDoItem.Desfeito, Mensagens.Ler("FilaDesfeitoAoAbortar"));
        servico.Salvar();
        return Mensagens.Formatar("FilaVoltouAoHead", Fila.Destino);
    }

    async Task<bool> ArquivosIgnoradosEmRiscoAsync(string repo, string atual, string inicial, CancellationToken cancelar)
    {
        var ignorados = await git.ExecutarBrutoAsync(
            Git.Em(repo).Comando("ls-files").Opcao("--others").Opcao("--ignored").Opcao("--exclude-standard").Opcao("--directory").Opcao("-z"), cancelar);
        if (!ignorados.Sucesso) return true;
        if (ignorados.Texto.Length == 0) return false;

        var gravados = await git.ExecutarBrutoAsync(
            Git.Em(repo).Comando("diff").Opcao("--name-only").Opcao("--no-renames").Opcao("--diff-filter=ACMRT").Opcao("-z").Argumento(atual).Argumento(inicial), cancelar);
        if (!gravados.Sucesso) return true;
        var locais = ignorados.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        return gravados.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Any(caminho => locais.Any(ignorado => CaminhosSobrepostos(caminho, ignorado.TrimEnd('/'))));
    }

    static bool CaminhosSobrepostos(string primeiro, string segundo) =>
        primeiro.Equals(segundo, StringComparison.OrdinalIgnoreCase)
        || primeiro.StartsWith(segundo + "/", StringComparison.OrdinalIgnoreCase)
        || segundo.StartsWith(primeiro + "/", StringComparison.OrdinalIgnoreCase);

    async Task<bool> SoCommitsDaFilaAsync(string repo, string inicial, string atual, List<ItemDaFila> aplicados, CancellationToken cancelar)
    {
        var hashes = aplicados.Select(i => i.HeadAplicado).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!hashes.Contains(atual) || hashes.Contains("") || !await consultas.EhAncestralAsync(repo, inicial, atual, cancelar)) return false;
        var historico = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-list").Argumento(inicial + ".." + atual), cancelar);
        return historico.Sucesso && hashes.SetEquals(historico.Linhas());
    }

    async Task<string?> EncerrarCherryPickAsync(ItemDaFila item, string opcao, CancellationToken cancelar)
    {
        var ativo = await LerRefAsync(item.Caminho, "CHERRY_PICK_HEAD", cancelar);
        if (ativo.Length == 0) return null;
        if (!await EhDaFilaAsync(item, ativo, cancelar)) return Mensagens.Ler("FilaNaoCorresponde");
        var resultado = await git.ExecutarAsync(Git.Em(item.Caminho).Comando("cherry-pick").Opcao(opcao), cancelar);
        return resultado.EhOk ? null : resultado.Erro.Causa;
    }

    async Task<bool> EhDaFilaAsync(ItemDaFila item, string ativo, CancellationToken cancelar) =>
        !item.Resolvido && item.HeadAntes.Length > 0 && string.Equals(ativo, item.Hash, StringComparison.OrdinalIgnoreCase)
        && await consultas.BranchAtualAsync(item.Caminho, cancelar) == Fila.Destino
        && await LerRefAsync(item.Caminho, "HEAD", cancelar) == item.HeadAntes;

    async Task<string> LerRefAsync(string repo, string referencia, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Argumento(referencia), cancelar);
        return saida.Sucesso ? saida.PrimeiraLinha() : "";
    }

    // Sem cherry-pick em andamento: o usuário concluiu pelo git (commit com a linha -x) ou abortou.
    async Task<(Retomada, string)> ConcluidoPorForaAsync(ItemDaFila item, CancellationToken cancelar)
    {
        var repo = item.Caminho;
        var corpo = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("log").Opcao("-1").Opcao("--format=%B"), cancelar)).Texto;
        var pai = await LerRefAsync(repo, "HEAD^", cancelar);
        if (item.HeadAntes.Length > 0 && pai == item.HeadAntes
            && await consultas.BranchAtualAsync(repo, cancelar) == Fila.Destino
            && corpo.Split('\n', StringSplitOptions.TrimEntries).Contains($"(cherry picked from commit {item.Hash})", StringComparer.OrdinalIgnoreCase))
        {
            item.HeadAplicado = await LerRefAsync(repo, "HEAD", cancelar);
            Concluir(item, EstadoDoItem.Aplicado, Mensagens.Ler("FilaConcluidoNoGit"));
            return (Retomada.Pronto, await BackupsSeConcluiuAsync());
        }

        if (await RecusaParaReaplicarAsync(cancelar) is { } recusa) return (Retomada.Erro, recusa.ToString());
        (item.Estado, item.Detalhe, item.Arquivos) = (EstadoDoItem.Pendente, "", []);
        Fila.Estado = EstadoDaFila.Parada;
        servico.Salvar();
        return (Retomada.Pronto, "");
    }

    void Concluir(ItemDaFila item, EstadoDoItem estado, string detalhe)
    {
        (item.Estado, item.Detalhe, item.Arquivos) = (estado, detalhe, []);
        Fila.Atual = Math.Min(Fila.Itens.IndexOf(item) + 1, Fila.Itens.Count);
        Fila.Estado = Fila.Pendentes == 0 ? EstadoDaFila.Concluida : EstadoDaFila.Parada;
        servico.Salvar();
    }

    /// <summary>O último commit resolvido aqui conclui a fila sem passar pelo motor: os backups saem neste ponto.</summary>
    async Task<string> BackupsSeConcluiuAsync()
    {
        if (Fila.Estado != EstadoDaFila.Concluida) return "";
        var relatorio = await backups.RemoverAsync(Fila, CancellationToken.None);
        servico.Salvar();
        return string.Join("\n", relatorio.Select(o => o.Texto));
    }

    async Task<List<string>> ArquivosEmConflitoAsync(string repo, CancellationToken cancelar) =>
        [.. (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("diff").Opcao("--name-only").Opcao("--diff-filter=U"), cancelar)).Linhas()];

    // Arquivos preparados que ainda têm marcadores de conflito.
    async Task<List<string>> ComMarcadoresAsync(string repo, CancellationToken cancelar)
    {
        var preparados = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("diff").Opcao("--cached").Opcao("--name-only"), cancelar)).Linhas();
        if (preparados.Count == 0) return [];
        var args = Git.Em(repo).Comando("grep").Opcao("--cached").Opcao("-l").Opcao("-I").Opcao("-E").Argumento("^(<<<<<<<|>>>>>>>) ").Caminhos(preparados);
        return [.. (await git.ExecutarBrutoAsync(args, cancelar)).Linhas()];
    }

    static string Resumo(List<string> arquivos) => string.Join(", ", arquivos.Take(4)) + (arquivos.Count > 4 ? "..." : "");
}
