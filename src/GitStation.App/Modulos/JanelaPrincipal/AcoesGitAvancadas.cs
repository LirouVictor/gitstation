using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed class AcoesGitAvancadas(GitAvancado git, SugestoesDeBranches sugestoes, AcoesGit acoes,
    IProjetos projetos, IServicoDeDialogos dialogos, IServicoDeJanelas janelas, CoordenadorDeOperacoes coordenador)
{
    public Task RebaseAsync(Projeto projeto, string? primeiroCommit = null) => acoes.Proteger(async () =>
    {
        var repo = projeto.Caminho;
        var revisao = primeiroCommit is null ? await EscolherBaseAsync(projeto) : primeiroCommit + "^";
        if (revisao is null) return;
        var plano = await git.PlanejarRebaseAsync(repo, revisao);
        if (!plano.EhOk)
        {
            await dialogos.MostrarErroAsync(plano.Erro);
            return;
        }
        if (primeiroCommit is not null && !plano.Valor.Commits.Any(c => c.Hash == primeiroCommit))
        {
            await dialogos.InformarAsync("Rebase interativo", "Escolha um commit que faça parte da branch atual.");
            return;
        }

        if (await janelas.AbrirDialogoAsync(JanelaDeRebaseInterativo.Id, new PedidoDeRebaseVisual(projeto, plano.Valor)) is string texto)
            await ExecutarAsync(projeto, "git.rebase", "Rebase interativo", ct => git.RebaseInterativoAsync(repo, plano.Valor, texto, ct), destrutiva: true);
    });

    async Task<string?> EscolherBaseAsync(Projeto projeto)
    {
        var commits = await git.PrimeirosCommitsDoRebaseAsync(projeto.Caminho);
        var opcoes = commits.ToDictionary(c => $"{c.Curto} · {c.Assunto}", c => $"{c.Hash}^", StringComparer.Ordinal);
        string[] rotulos = [.. opcoes.Keys];
        var padrao = rotulos.Length > 0 ? rotulos[Math.Min(2, rotulos.Length - 1)] : "";
        var resposta = await Perguntar(new("Rebase interativo",
            $"Escolha o primeiro commit a editar em {projeto.Nome}. Para usar uma base explícita, digite a revisão anterior a ele.",
            [new CampoEscolha("base", "Primeiro commit a editar ou revisão de base", rotulos, padrao)],
            "Montar plano", Largura: 760, Altura: 350));
        return resposta is null ? null : opcoes.GetValueOrDefault(resposta.Texto("base"), resposta.Texto("base"));
    }

    public Task BisectAsync(Projeto projeto) => acoes.Proteger(() =>
    {
        janelas.Abrir(JanelaDeBisect.Id, projeto);
        return Task.CompletedTask;
    });

    internal Task<Erro?> ExecutarBisectAsync(Projeto projeto, PassoDoBisect passo, string boa, string ruim, string? revisaoEsperada) =>
        ExecutarNoPainelAsync(projeto, "git.bisect", "Bisect", ct => git.BisectAsync(projeto.Caminho, passo, boa, ruim, ct, revisaoEsperada));

    public Task WorktreesAsync(Projeto projeto) => acoes.Proteger(() =>
    {
        janelas.Abrir(JanelaDeWorktrees.Id, projeto);
        return Task.CompletedTask;
    });

    internal Task<Erro?> BloquearWorktreeAsync(Projeto projeto, WorktreeGit pasta)
    {
        var bloquear = !pasta.Bloqueada;
        var acao = bloquear ? "Bloquear worktree" : "Desbloquear worktree";
        return ExecutarNoPainelAsync(projeto, "git.worktree", acao, ct => git.BloquearWorktreeAsync(projeto.Caminho, pasta.Caminho, bloquear, ct));
    }

    internal async Task<Erro?> RemoverWorktreeAsync(Projeto projeto, WorktreeGit pasta)
    {
        if (await dialogos.ConfirmarAsync(new Previa("Remover worktree?", "O Git vai remover a pasta vinculada. A remoção é recusada se houver arquivos ou alterações locais.",
            [pasta.Caminho])))
            return await ExecutarNoPainelAsync(projeto, "git.worktree", "Remover worktree", ct => git.RemoverWorktreeAsync(projeto.Caminho, pasta, ct));
        return null;
    }

    internal async Task<Erro?> AdicionarWorktreeAsync(Projeto projeto)
    {
        var repo = projeto.Caminho;
        var revisoes = await sugestoes.RevisoesAsync([projeto]);
        if (await Perguntar(new("Adicionar worktree", "Uma nova pasta permite trabalhar em outra branch sem mudar a pasta atual.",
        [
            new CampoTexto("pasta", "Caminho absoluto da nova pasta", Obrigatorio: true),
            new CampoEscolha("base", "Branch local ou revisão de base para uma nova branch", revisoes),
            new CampoTexto("nova", "Nome da nova branch (opcional)"),
        ], "Adicionar", Altura: 480)) is { } adicionar)
            return await ExecutarNoPainelAsync(projeto, "git.worktree", "Adicionar worktree",
                ct => git.AdicionarWorktreeAsync(repo, adicionar.Texto("pasta"), adicionar.Texto("base"), adicionar.Texto("nova"), ct));
        return null;
    }

    async Task<RespostaDeFormulario?> Perguntar(PedidoDeFormulario pedido) =>
        await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) as RespostaDeFormulario;

    Task ExecutarAsync(Projeto projeto, string id, string nome, Func<CancellationToken, Task<Resultado<SaidaProcesso>>> executar, bool destrutiva = false) =>
        acoes.Rodar(new OperacaoGitAvancada(projetos, dialogos, coordenador, projeto, id, nome, destrutiva, executar), default);

    async Task<Erro?> ExecutarNoPainelAsync(Projeto projeto, string id, string nome, Func<CancellationToken, Task<Resultado<SaidaProcesso>>> executar)
    {
        // O próprio painel exibe o resultado de cada etapa, enquanto o coordenador continua serializando as operações.
        var operacao = new OperacaoGitAvancada(projetos, new DialogosDiff(), coordenador, projeto, id, nome, false, executar);
        var resultado = await coordenador.ExecutarAsync(operacao, default);
        if (resultado is null) return new("Já há uma operação em andamento.");
        if (!resultado.EhOk) return resultado.Erro;
        return resultado.Valor.Itens.Count > 0 ? resultado.Valor.Itens[0].Resultado.Erro : Erro.Cancelado;
    }
}
