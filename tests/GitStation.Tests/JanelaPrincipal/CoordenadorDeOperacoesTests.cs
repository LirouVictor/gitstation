using GitStation.Core.Operacoes.Checkout;
using GitStation.Core.Armazenamento;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Operacoes.Pull;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Operacoes.Sync;
using GitStation.Core.Saida;

namespace GitStation.Tests.JanelaPrincipal;

/// <summary>A operação do começo ao fim, como a janela principal a roda: coordenador, Saída e resumo, em repositório real em %TEMP%.</summary>
public sealed class CoordenadorDeOperacoesTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly GitExecutor _git = GitDeTeste.Criar();
    readonly ProjetosEmMemoria _projetos = new();
    readonly SaidaDeOperacoes _saida = new();
    readonly DialogosFalsos _interno = new();
    readonly DialogosComResumoNaSaida _dialogos;
    readonly CoordenadorDeOperacoes _coordenador;
    readonly ConsultasGit _consultas;

    public CoordenadorDeOperacoesTests()
    {
        _consultas = new ConsultasGit(_git);
        _dialogos = new DialogosComResumoNaSaida(_interno, _saida);
        _coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), _saida);
        _projetos.Adicionar(_repo.ComoProjeto("p1"));
        _projetos.Marcar(_repo.Caminho, true);
    }

    public void Dispose()
    {
        _coordenador.Dispose();
        _repo.Dispose();
    }

    [Fact]
    public async Task Fetch_escreve_comando_progresso_e_resumo_na_Saida_sem_abrir_dialogo()
    {
        _repo.AvancarOrigin();
        ResumoDoLote<ResultadoDeFetch>? recebido = null;
        _dialogos.ResumoPronto += r => recebido = (ResumoDoLote<ResultadoDeFetch>)r;
        var fetch = new FetchEmLote(_projetos, _dialogos, _coordenador, _git);

        var r = await _coordenador.ExecutarAsync(fetch, new OpcoesDeFetch());

        r!.EhOk.Should().BeTrue();
        recebido.Should().NotBeNull();
        _interno.Resumos.Should().BeEmpty("o resumo vai para a Saída e para o aviso do canto, não para um diálogo");
        var texto = _saida.Texto();
        texto.Should().Contain("> Fetch").And.Contain("[1/1] p1…").And.Contain("== Fetch: 1 ok").And.Contain("✓ p1: Atualizado");
        _saida.Linhas.Should().Contain(l => l.Tipo == TipoDeLinha.Comando).And.Contain(l => l.Tipo == TipoDeLinha.Ok);
        _coordenador.EmAndamento.Should().BeFalse();
    }

    [Fact]
    public async Task Log_detalhado_mostra_criacao_e_push_da_tag_sem_capturar_checagens_fora_do_lote()
    {
        _saida.DetalharGit = true;
        var git = GitDeTeste.Criar(_saida);
        await git.ExecutarAsync(Git.Em(_repo.Caminho).Comando("status"));
        _saida.Texto().Should().BeEmpty();
        var tags = new TagEmMassaEmLote(_projetos, _dialogos, _coordenador, git, new ConsultasGit(git));

        (await _coordenador.ExecutarAsync(tags, new OpcoesDeTag("teste-log")))!.Valor.Oks.Should().Be(1);

        _saida.Texto().Should().Contain("git tag teste-log HEAD").And.Contain("git push origin refs/tags/teste-log")
            .And.Contain("código 0").And.Contain("[new tag]").And.Contain("tag teste-log criada e enviada");
        _saida.DetalharGit = false;
        _saida.Limpar();
        (await _coordenador.ExecutarAsync(tags, new OpcoesDeTag("teste-resumido", Enviar: false)))!.Valor.Oks.Should().Be(1);
        _saida.Texto().Should().Contain("tag teste-resumido criada").And.NotContain("git tag teste-resumido HEAD");
    }

    [Fact]
    public async Task Logs_de_lotes_com_o_mesmo_titulo_reabrem_separados_e_com_detalhes()
    {
        var arquivo = new Armazenamento<RegistroDeAtividade[]>(new(_repo.Raiz), "atividades", padrao: () => []);
        var git = GitDeTeste.Criar(_saida);
        var tags = new TagEmMassaEmLote(_projetos, _dialogos, _coordenador, git, new ConsultasGit(git));
        using (var atividade = new AtividadeDaSessao(_dialogos, arquivo: arquivo))
        {
            _saida.DetalharGit = false;
            await _coordenador.ExecutarAsync(tags, new OpcoesDeTag("primeira", Enviar: false));
            _saida.Escrever("Mensagem entre lotes");
            await _coordenador.ExecutarAsync(tags, new OpcoesDeTag("segunda", Enviar: false));
            _saida.Texto().Should().NotContain("git tag segunda HEAD");
            _saida.Limpar();
        }

        using var reaberta = new AtividadeDaSessao(arquivo: arquivo);
        reaberta.Historico.Should().HaveCount(2);
        var (segundo, primeiro) = (reaberta.Historico[0], reaberta.Historico[1]);
        primeiro.TituloNaSaida.Should().Be(segundo.TituloNaSaida);
        primeiro.Log.Select(l => l.Texto).Should().Contain(s => s.Contains("git tag primeira HEAD")).And.NotContain(s => s.Contains("segunda"));
        segundo.Log.Select(l => l.Texto).Should().Contain(s => s.Contains("git tag segunda HEAD"))
            .And.NotContain(s => s.Contains("primeira") || s.Contains("Mensagem entre lotes"));
        primeiro.Log[0].Tipo.Should().Be(TipoDeLinha.Comando);
        segundo.Log.Should().Contain(l => l.Tipo == TipoDeLinha.Titulo);
    }

    [Fact]
    public async Task Pull_traz_o_commit_do_origin()
    {
        _repo.AvancarOrigin();
        var pull = new PullEmLote(_projetos, _dialogos, _coordenador, _git, _consultas);

        var r = await _coordenador.ExecutarAsync(pull, new OpcoesDePull());

        r!.Valor.Oks.Should().Be(1);
        _repo.Rodar("log", "-1", "--format=%s").Should().Be("Commit remoto");
    }

    [Fact]
    public async Task Sync_preserva_alteracoes_locais()
    {
        _repo.AvancarOrigin();
        File.WriteAllText(Path.Combine(_repo.Caminho, "README.md"), "alterado\n");
        var guarda = new GuardaDePendencias(_git, _consultas);
        var sync = new SyncEmLote(_projetos, _dialogos, _coordenador, _git, _consultas, guarda);

        var r = await _coordenador.ExecutarAsync(sync, new OpcoesDeSync());

        r!.Valor.Oks.Should().Be(1);
        _repo.Rodar("log", "-1", "--format=%s").Should().Be("Commit remoto");
        File.ReadAllText(Path.Combine(_repo.Caminho, "README.md")).Should().Be("alterado\n");
    }

    [Fact]
    public async Task Checkout_com_auto_stash_troca_de_branch_e_guarda_as_pendencias()
    {
        File.WriteAllText(Path.Combine(_repo.Caminho, "README.md"), "pendente\n");
        var checkout = new CheckoutEmLote(_projetos, _dialogos, _coordenador, _git, _consultas,
            new AutoStash(_git, _consultas));

        var r = await _coordenador.ExecutarAsync(checkout, new OpcoesDeCheckout("develop", AutoStash: true));

        r!.Valor.Oks.Should().Be(1);
        _repo.BranchAtual.Should().Be("develop");
        _repo.Rodar("stash", "list").Should().Contain("GM-AUTO|main|", "as pendências ficaram guardadas para quando voltar para a main");
    }

    [Fact]
    public async Task Stash_com_nome_por_projeto()
    {
        File.WriteAllText(Path.Combine(_repo.Caminho, "README.md"), "mexi\n");
        var stash = new StashEmLote(_projetos, _dialogos, _coordenador, _git, _consultas);

        var r = await _coordenador.ExecutarAsync(stash, new OpcoesDeStash([new(_projetos.Todos[0], "minha-tarefa")]));

        r!.Valor.Oks.Should().Be(1);
        _repo.Rodar("stash", "list").Should().Contain("minha-tarefa");
        _saida.Texto().Should().Contain("stash \"minha-tarefa\" criado");
    }

    [Fact]
    public async Task Sem_projeto_marcado_o_erro_vai_para_a_Saida()
    {
        _projetos.MarcarGrupo(GruposEspeciais.Todos, false);
        var fetch = new FetchEmLote(_projetos, _dialogos, _coordenador, _git);

        var r = await _coordenador.ExecutarAsync(fetch, new OpcoesDeFetch());

        r!.EhOk.Should().BeFalse();
        _saida.Linhas.Should().Contain(l => l.Tipo == TipoDeLinha.Erro && l.Texto.Contains("Nenhum projeto marcado"));
    }

    [Fact]
    public async Task Parar_apos_o_atual_deixa_o_primeiro_terminar_e_nao_comeca_o_segundo()
    {
        var segundo = RepositorioDescartavel.Criar();
        try
        {
            using var atividade = new AtividadeDaSessao(_dialogos);
            _projetos.Adicionar(segundo.ComoProjeto("p2"));
            _projetos.Marcar(segundo.Caminho, true);
            var operacao = new OperacaoLenta(_projetos, _dialogos, _coordenador);

            var execucao = _coordenador.ExecutarAsync(operacao, 0);
            await operacao.PrimeiroIniciou.Task;
            _saida.Escrever("Mensagem fora do escopo em execução");
            _saida.Limpar();
            _coordenador.PararApos();
            operacao.Liberar.SetResult();
            var r = await execucao;

            r!.Valor.Interrompido.Should().BeTrue();
            r.Valor.Itens.Should().ContainSingle();
            r.Valor.NaoExecutados.Should().Equal("p2");
            _saida.Texto().Should().Contain("Parando após o projeto atual").And.Contain("Não executados: p2");
            var log = atividade.Ultimo!.Log.Select(l => l.Texto);
            log.Should().Contain("[1/2] p1…").And.Contain("Parando após o projeto atual…").And.NotContain("Mensagem fora do escopo em execução");
        }
        finally
        {
            segundo.Dispose();
        }
    }

    [Fact]
    public async Task Cancelar_agora_interrompe_o_atual_solta_a_trava_e_nao_comeca_o_segundo()
    {
        var segundo = RepositorioDescartavel.Criar();
        try
        {
            _projetos.Adicionar(segundo.ComoProjeto("p2"));
            _projetos.Marcar(segundo.Caminho, true);
            var operacao = new OperacaoQueTrava(_projetos, _dialogos, _coordenador);
            var execucao = _coordenador.ExecutarAsync(operacao, 0);
            await operacao.Iniciou.Task;

            _coordenador.Cancelar();
            var r = await execucao.WaitAsync(TimeSpan.FromSeconds(10));

            r!.Valor.Interrompido.Should().BeTrue();
            r.Valor.Itens.Should().ContainSingle().Which.Resultado.Erro.Should().Be(Erro.Cancelado);
            r.Valor.NaoExecutados.Should().Equal("p2");
            operacao.Projetos.Should().Equal("p1");
            File.Exists(Path.Combine(_repo.Caminho, ".git", "index.lock")).Should().BeFalse("a trava era do git interrompido");
            _saida.Texto().Should().Contain("Cancelando").And.Contain("p1: removido o index.lock");
            _coordenador.EmAndamento.Should().BeFalse();
        }
        finally
        {
            segundo.Dispose();
        }
    }

    [Fact]
    public async Task Trava_mais_antiga_que_o_git_interrompido_nao_e_removida()
    {
        var trava = Path.Combine(_repo.Caminho, ".git", "index.lock");
        await File.WriteAllTextAsync(trava, "");
        File.SetLastWriteTimeUtc(trava, DateTime.UtcNow.AddMinutes(-5));

        (await TravaDoGitInterrompido.RemoverAsync(_repo.Caminho, DateTime.UtcNow, TimeSpan.Zero)).Should().BeFalse();
        File.Exists(trava).Should().BeTrue("é de outro git, de antes do cancelamento");
        File.Delete(trava);
    }

    [Fact]
    public async Task Segunda_operacao_enquanto_uma_roda_e_recusada()
    {
        var operacao = new OperacaoLenta(_projetos, _dialogos, _coordenador);
        var primeira = _coordenador.ExecutarAsync(operacao, 0);
        await operacao.PrimeiroIniciou.Task;

        (await _coordenador.ExecutarAsync(new OperacaoLenta(_projetos, _dialogos, _coordenador), 0)).Should().BeNull();

        operacao.Liberar.SetResult();
        await primeira;
    }

    /// <summary>Faz o que um git parado no meio faz: cria o index.lock e espera, até ser cancelado.</summary>
    sealed class OperacaoQueTrava(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso)
        : OperacaoEmLote<int, int>(projetos, dialogos, progresso)
    {
        public TaskCompletionSource Iniciou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string> Projetos { get; } = [];

        public override string Id => "teste.trava";

        public override string Nome => "Trava";

        protected override async Task<ResultadoDoProjeto<int>> ExecutarEmProjeto(Projeto projeto, int opcoes, CancellationToken cancelar)
        {
            Projetos.Add(projeto.Nome);
            await File.WriteAllTextAsync(Path.Combine(projeto.Caminho, ".git", "index.lock"), "", CancellationToken.None);
            Iniciou.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancelar);
            return ResultadoDoProjeto<int>.Ok(1, "feito");
        }
    }

    sealed class OperacaoLenta(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso)
        : OperacaoEmLote<int, int>(projetos, dialogos, progresso)
    {
        public TaskCompletionSource PrimeiroIniciou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override string Id => "teste.lenta";

        public override string Nome => "Lenta";

        protected override async Task<ResultadoDoProjeto<int>> ExecutarEmProjeto(Projeto projeto, int opcoes, CancellationToken cancelar)
        {
            PrimeiroIniciou.TrySetResult();
            await Liberar.Task;
            return ResultadoDoProjeto<int>.Ok(1, "feito");
        }
    }
}
