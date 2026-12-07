using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed class AcoesGitAvancadas(GitAvancado git, SugestoesDeBranches sugestoes, AcoesGit acoes,
    IProjetos projetos, IServicoDeDialogos dialogos, IServicoDeJanelas janelas, CoordenadorDeOperacoes coordenador,
    ServicoDiff servicoDiff, JanelaDiff.Fabrica diff)
{
    public Task CombinarAsync(Projeto projeto, IReadOnlyList<string> selecionados, Func<Task> recarregar) => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
        var repo = projeto.Caminho;
        var previa = await git.PrepararCombinacaoAsync(repo, selecionados);
        if (!previa.EhOk)
        {
            await dialogos.MostrarErroAsync(previa.Erro);
            return;
        }
        var arquivos = await servicoDiff.ListarRevisoesAsync(repo, previa.Valor.Revisoes);
        if (!arquivos.EhOk)
        {
            await dialogos.MostrarErroAsync(arquivos.Erro);
            return;
        }

        var resposta = await Perguntar(FormularioDaCombinacao(projeto, previa.Valor, arquivos.Valor));
        if (resposta is null) return;
        var operacao = new OperacaoGitAvancada(projetos, dialogos, coordenador, projeto, "git.combinar-commits",
            Textos.Ler("CombinarCommits"), true, ct => git.CombinarCommitsAsync(repo, previa.Valor, resposta.Texto("mensagem"), ct));
        var resultado = await coordenador.ExecutarAsync(operacao, default);
        if (resultado is { EhOk: true }) await recarregar();
        else if (resultado is { EhOk: false } && resultado.Erro != Erro.Cancelado) await dialogos.MostrarErroAsync(resultado.Erro);
    });

    PedidoDeFormulario FormularioDaCombinacao(Projeto projeto, PreviaDeCombinacao previa, IReadOnlyList<ArquivoAlterado> arquivos)
    {
        var plano = previa.Plano;
        var posteriores = plano.Commits.Count - previa.Quantidade;
        var campos = new List<CampoDeFormulario>
        {
            new CampoTexto("mensagem", Textos.Ler("MensagemCommit"), previa.Mensagem, VariasLinhas: true, Obrigatorio: true),
            new CampoInformacao("commits", Textos.Ler("CombinarSelecao"), [.. plano.Commits.Take(previa.Quantidade)
                .Select(c => $"{c.Curto} · {c.Assunto}")]),
            new CampoInformacao("reescrita", Textos.Ler("CombinarHistorico"), [posteriores == 0
                ? Textos.Ler("CombinarSemPosteriores") : Textos.Formatar("CombinarPosteriores", posteriores)]),
        };
        if (previa.Remotas.Count > 0)
            campos.Add(new CampoInformacao("remotas", Textos.Ler("Publicacao"), [Textos.Ler("CombinarPublicado"), .. previa.Remotas]));
        campos.Add(arquivos.Count == 0
            ? new CampoInformacao("arquivos", Textos.Ler("Arquivos"), [Textos.Ler("CombinarSemArquivos")])
            : new CampoInformacao("arquivos", Textos.Ler("CombinarArquivos"), [.. arquivos.Select(a => $"{a.Caminho} · {a.Descricao}")],
                (dona, i) => diff.AbrirAsync(new(projeto.Caminho, arquivos[i].Caminho, previa.Revisoes), dona, modal: true).SemEsperar()));
        return new(Textos.Ler("CombinarCommits"), Textos.Formatar("CombinarContexto", projeto.Nome, plano.Branch),
            campos, Textos.Ler("CombinarConfirmar"), Largura: 820, Altura: 700);
    }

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
            await dialogos.InformarAsync(Textos.Ler("InterfaceRebaseInterativo"), Textos.Ler("OperacaoEscolhaUmCommitQueFacaParte"));
            return;
        }

        if (await janelas.AbrirDialogoAsync(JanelaDeRebaseInterativo.Id, new PedidoDeRebaseVisual(projeto, plano.Valor)) is string texto)
            await ExecutarAsync(projeto, "git.rebase", Textos.Ler("InterfaceRebaseInterativo"), ct => git.RebaseInterativoAsync(repo, plano.Valor, texto, ct), destrutiva: true);
    });

    async Task<string?> EscolherBaseAsync(Projeto projeto)
    {
        var commits = await git.PrimeirosCommitsDoRebaseAsync(projeto.Caminho);
        var opcoes = commits.ToDictionary(c => $"{c.Curto} · {c.Assunto}", c => $"{c.Hash}^", StringComparer.Ordinal);
        string[] rotulos = [.. opcoes.Keys];
        var padrao = rotulos.Length > 0 ? rotulos[Math.Min(2, rotulos.Length - 1)] : "";
        var resposta = await Perguntar(new(Textos.Ler("InterfaceRebaseInterativo"),
            Textos.Formatar("RebaseEscolherPrimeiroCommit", projeto.Nome),
            [new CampoEscolha("base", Textos.Ler("OperacaoPrimeiroCommitAEditarOuRevisao"), rotulos, padrao)],
            Textos.Ler("OperacaoMontarPlano"), Largura: 760, Altura: 350));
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
        var acao = bloquear ? Textos.Ler("OperacaoBloquearWorktree") : Textos.Ler("OperacaoDesbloquearWorktree");
        return ExecutarNoPainelAsync(projeto, "git.worktree", acao, ct => git.BloquearWorktreeAsync(projeto.Caminho, pasta.Caminho, bloquear, ct));
    }

    internal async Task<Erro?> RemoverWorktreeAsync(Projeto projeto, WorktreeGit pasta)
    {
        if (await dialogos.ConfirmarAsync(new Previa(Textos.Ler("OperacaoRemoverWorktree"), Textos.Ler("OperacaoOGitVaiRemoverAPasta"),
            [pasta.Caminho]) { Destrutiva = true }))
            return await ExecutarNoPainelAsync(projeto, "git.worktree", Textos.Ler("OperacaoRemoverWorktree2"), ct => git.RemoverWorktreeAsync(projeto.Caminho, pasta, ct));
        return null;
    }

    internal async Task<Erro?> AdicionarWorktreeAsync(Projeto projeto)
    {
        var repo = projeto.Caminho;
        var revisoes = await sugestoes.RevisoesAsync([projeto]);
        if (await Perguntar(new(Textos.Ler("InterfaceAdicionarWorktree"), Textos.Ler("OperacaoUmaNovaPastaPermiteTrabalharEm"),
        [
            new CampoTexto("pasta", Textos.Ler("OperacaoCaminhoAbsolutoDaNovaPasta"), Obrigatorio: true),
            new CampoEscolha("base", Textos.Ler("OperacaoBranchLocalOuRevisaoDeBase"), revisoes),
            new CampoTexto("nova", Textos.Ler("OperacaoNomeDaNovaBranchOpcional")),
        ], Textos.Ler("OperacaoAdicionar"), Altura: 480)) is { } adicionar)
            return await ExecutarNoPainelAsync(projeto, "git.worktree", Textos.Ler("InterfaceAdicionarWorktree"),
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
        if (resultado is null) return new(Textos.Ler("OperacaoJaHaUmaOperacaoEmAndamento"));
        if (!resultado.EhOk) return resultado.Erro;
        return resultado.Valor.Itens.Count > 0 ? resultado.Valor.Itens[0].Resultado.Erro : Erro.Cancelado;
    }
}
