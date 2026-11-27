using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed class AcoesGitAvancadas(GitAvancado git, ExploradorGit explorador, SugestoesDeBranches sugestoes, AcoesGit acoes,
    IProjetos projetos, IServicoDeDialogos dialogos, IServicoDeJanelas janelas, CoordenadorDeOperacoes coordenador)
{
    public Task RebaseAsync(Projeto projeto) => acoes.Proteger(async () =>
    {
        var repo = projeto.Caminho;
        var refs = await sugestoes.RevisoesAsync([projeto]);
        var baseDoRebase = await Perguntar(new("Rebase interativo", $"Escolha a revisão anterior ao primeiro commit que deseja editar em {projeto.Nome}.",
            [new CampoEscolha("base", "Base do rebase", refs, "HEAD~3")], "Montar plano", Altura: 350));
        if (baseDoRebase is null) return;
        var plano = await git.PlanejarRebaseAsync(repo, baseDoRebase.Texto("base"));
        if (!plano.EhOk)
        {
            await dialogos.MostrarErroAsync(plano.Erro);
            return;
        }

        var texto = string.Join(Environment.NewLine, plano.Valor.Commits.Select(c => $"pick {c.Hash} {c.Assunto}"));
        var pedido = new PedidoDeFormulario("Plano do rebase interativo", $"Branch {plano.Valor.Branch} · commits do mais antigo ao mais novo.",
        [
            new CampoTexto("plano", "Reordene as linhas ou escolha pick, edit, squash, fixup ou drop", texto, VariasLinhas: true, Obrigatorio: true,
                Dica: "O Git preserva a mensagem original em pick. Edit pausa para alterações. Squash combina mensagens; fixup mantém a do commit anterior."),
        ], "Revisar e executar", Largura: 900, Altura: 490);
        while (await Perguntar(pedido) is { } resposta)
        {
            texto = resposta.Texto("plano");
            var validacao = GitAvancado.InterpretarPlano(texto, plano.Valor);
            if (validacao.EhOk)
            {
                if (await dialogos.ConfirmarAsync(new Previa("Executar rebase interativo", $"Reescrever os commits de {plano.Valor.Branch}?",
                    [.. validacao.Valor.Select(p => $"{p.Acao} {p.Hash[..10]}")])))
                    await ExecutarAsync(projeto, "git.rebase", "Rebase interativo", ct => git.RebaseInterativoAsync(repo, plano.Valor, texto, ct), destrutiva: true);
                return;
            }
            await dialogos.MostrarErroAsync(validacao.Erro);
            pedido = pedido with { Campos = [((CampoTexto)pedido.Campos[0]) with { Valor = texto }] };
        }
    });

    public Task BisectAsync(Projeto projeto) => acoes.Proteger(async () =>
    {
        var repo = projeto.Caminho;
        if (!await git.BisectAtivoAsync(repo))
        {
            var refs = await sugestoes.RevisoesAsync([projeto]);
            if (await Perguntar(new("Iniciar bisect", "O Git vai mudar temporariamente a revisão desta pasta. Teste cada revisão e marque o resultado no menu Bisect.",
                [new CampoEscolha("bom", "Revisão que funcionava", refs), new CampoEscolha("ruim", "Revisão com o problema", refs, "HEAD")],
                "Iniciar bisect", Altura: 430)) is { } inicio)
                await ExecutarAsync(projeto, "git.bisect", "Iniciar bisect", ct => git.BisectAsync(repo, PassoDoBisect.Iniciar, inicio.Texto("bom"), inicio.Texto("ruim"), ct));
            return;
        }

        var head = await explorador.ResolverAsync(repo, "HEAD");
        string[] rotulos = ["Funcionou", "Apresentou o problema", "Pular revisão", "Encerrar e voltar à revisão inicial"];
        if (await Perguntar(new("Bisect em andamento", head.EhOk ? $"Revisão atual de {projeto.Nome} · {head.Valor[..10]}" : projeto.Nome,
            [new CampoOpcoes("acao", "Resultado do teste", rotulos)], "Aplicar", Altura: 360)) is not { } resposta) return;
        var passo = Array.IndexOf(rotulos, resposta.Texto("acao")) switch
        {
            0 => PassoDoBisect.Bom,
            1 => PassoDoBisect.Ruim,
            2 => PassoDoBisect.Pular,
            _ => PassoDoBisect.Encerrar,
        };
        await ExecutarAsync(projeto, "git.bisect", "Bisect", ct => git.BisectAsync(repo, passo, "", "", ct));
    });

    public Task WorktreesAsync(Projeto projeto) => acoes.Proteger(async () =>
    {
        var repo = projeto.Caminho;
        var lista = await git.WorktreesAsync(repo);
        if (!lista.EhOk)
        {
            await dialogos.MostrarErroAsync(lista.Erro);
            return;
        }
        if (await Perguntar(new("Worktrees", $"Pastas de trabalho vinculadas a {projeto.Nome}.",
        [
            new CampoInformacao("lista", "Pastas", [.. lista.Valor.Select(w => $"{w.Caminho} · {(w.Branch.Length > 0 ? w.Branch : $"detached ({w.Hash[..Math.Min(9, w.Hash.Length)]})")}{(w.Principal ? " · principal" : "")}{(w.Bloqueada ? " · bloqueada" : "")}")]),
            new CampoOpcoes("acao", "Ação", ["Adicionar pasta de trabalho", "Remover pasta vinculada", "Bloquear pasta vinculada", "Desbloquear pasta vinculada"]),
        ], "Continuar", Altura: 530)) is not { } resposta) return;
        var acao = resposta.Texto("acao");
        if (acao is "Bloquear pasta vinculada" or "Desbloquear pasta vinculada")
        {
            var bloquear = acao == "Bloquear pasta vinculada";
            var candidatas = lista.Valor.Where(w => !w.Principal && w.Bloqueada != bloquear).Select(w => w.Caminho).ToArray();
            if (candidatas.Length == 0)
            {
                await dialogos.InformarAsync("Worktrees", "Nenhuma pasta vinculada disponível para essa ação.");
                return;
            }
            if (await Perguntar(new(acao, "Escolha a pasta de trabalho.", [new CampoOpcoes("pasta", "Pasta vinculada", candidatas)], "Confirmar", Altura: 340)) is { } selecionar)
                await ExecutarAsync(projeto, "git.worktree", acao, ct => git.BloquearWorktreeAsync(repo, selecionar.Texto("pasta"), bloquear, ct));
            return;
        }
        if (acao == "Remover pasta vinculada")
        {
            var removiveis = lista.Valor.Where(w => !w.Principal && !w.Bloqueada).Select(w => w.Caminho).ToArray();
            if (removiveis.Length == 0)
            {
                await dialogos.InformarAsync("Worktrees", "Nenhuma pasta vinculada pode ser removida.");
                return;
            }
            if (await Perguntar(new("Remover worktree", "A remoção apaga a pasta vinculada. O Git recusa pastas com alterações locais.",
                [new CampoOpcoes("pasta", "Pasta vinculada", removiveis)], "Remover", Altura: 370)) is { } remover)
                await ExecutarAsync(projeto, "git.worktree", "Remover worktree", ct => git.RemoverWorktreeAsync(repo, remover.Texto("pasta"), ct));
            return;
        }

        var revisoes = await sugestoes.RevisoesAsync([projeto]);
        if (await Perguntar(new("Adicionar worktree", "Uma nova pasta permite trabalhar em outra branch sem mudar a pasta atual.",
        [
            new CampoTexto("pasta", "Caminho absoluto da nova pasta", Obrigatorio: true),
            new CampoEscolha("base", "Branch local ou revisão de base para uma nova branch", revisoes),
            new CampoTexto("nova", "Nome da nova branch (opcional)"),
        ], "Adicionar", Altura: 480)) is { } adicionar)
            await ExecutarAsync(projeto, "git.worktree", "Adicionar worktree",
                ct => git.AdicionarWorktreeAsync(repo, adicionar.Texto("pasta"), adicionar.Texto("base"), adicionar.Texto("nova"), ct));
    });

    async Task<RespostaDeFormulario?> Perguntar(PedidoDeFormulario pedido) =>
        await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) as RespostaDeFormulario;

    Task ExecutarAsync(Projeto projeto, string id, string nome, Func<CancellationToken, Task<Resultado<SaidaProcesso>>> executar, bool destrutiva = false) =>
        acoes.Rodar(new OperacaoGitAvancada(projetos, dialogos, coordenador, projeto, id, nome, destrutiva, executar), default);
}
