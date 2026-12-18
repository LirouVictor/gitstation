namespace GitStation.Tests.Repos;

public class GitExecutorTests
{
    sealed class SshFixo(Dictionary<string, string?> variaveis) : IAmbienteSsh
    {
        public Task<IReadOnlyDictionary<string, string?>> ObterAsync(CancellationToken cancelar = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(variaveis);
    }

    [Fact]
    public async Task Envia_as_variaveis_que_impedem_pergunta_interativa()
    {
        var runner = new RunnerFalso();
        var git = new GitExecutor(runner, new SshFixo([]));

        await git.ExecutarAsync(Git.Em("repo").Comando("status"));

        var comando = runner.Comandos.Single();
        comando.Arquivo.Should().Be("git");
        comando.PastaDeTrabalho.Should().Be("repo");
        comando.Ambiente.Should().Contain("GIT_TERMINAL_PROMPT", "0")
            .And.Contain("GIT_EDITOR", "true")
            .And.Contain("GIT_SEQUENCE_EDITOR", "true")
            .And.Contain("GIT_PAGER", "cat");
    }

    [Fact]
    public async Task Fixa_as_mensagens_do_git_em_ingles_sem_mexer_na_codificacao()
    {
        var runner = new RunnerFalso();
        var ssh = new SshFixo(new() { ["LANGUAGE"] = "pt_BR", ["LC_MESSAGES"] = "pt_BR.UTF-8" });

        await new GitExecutor(runner, ssh).ExecutarAsync(Git.Em("repo").Comando("merge"));

        var ambiente = runner.Comandos.Single().Ambiente;
        ambiente.Should().Contain("LANGUAGE", "en_US:en").And.Contain("LC_MESSAGES", "en_US.UTF-8");
        ambiente.Should().NotContainKey("LC_ALL").And.NotContainKey("LC_CTYPE").And.NotContainKey("LANG");
    }

    [Theory]
    [InlineData("CONFLICT (content): Merge conflict in a.txt")]
    [InlineData("CONFLITO (conteúdo): Conflito de mesclagem em a.txt")]
    public async Task Conflito_e_reconhecido_em_ingles_e_em_portugues(string saida)
    {
        var git = new GitExecutor(new RunnerFalso(_ => RunnerFalso.Saida(1, texto: saida)), new SshFixo([]));

        var r = await git.ExecutarAsync(Git.Em("r").Comando("merge"));

        r.Erro.Causa.Should().Be("Conflito de merge");
    }

    [Theory]
    [InlineData("warning: unable to access 'C:/perfil/.config/git/ignore': Permission denied", "Conflito de merge")]
    [InlineData("fatal: unable to access 'https://example.invalid/repo/': Failed to connect", "Sem conexão com o remoto")]
    public async Task Distingue_aviso_de_acesso_local_de_falha_de_rede(string mensagem, string causa)
    {
        var runner = new RunnerFalso(_ => RunnerFalso.Saida(1, texto: "CONFLICT (content): Merge conflict in a.txt", erro: mensagem));
        var git = new GitExecutor(runner, new SshFixo([]));

        var resultado = await git.ExecutarAsync(Git.Em("repo").Comando("merge"));

        resultado.Erro.Causa.Should().Be(causa);
    }

    [Fact]
    public async Task Git_real_reconhece_o_conflito_e_mantem_acentos_nos_caminhos()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("checkout", "-b", "outra");
        repo.Commitar("ação.txt", "um\n", "Lado outra");
        repo.Rodar("checkout", "main");
        repo.Commitar("ação.txt", "dois\n", "Lado main");
        var git = GitDeTeste.Criar();

        var merge = await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("merge").Argumento("outra"));
        var status = await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("status").Opcao("--porcelain"));

        merge.Erro.Causa.Should().Be("Conflito de merge");
        status.Valor.Texto.Should().Contain("AA ação.txt");
    }

    [Fact]
    public async Task Log_detalhado_remove_credenciais_dos_argumentos_e_da_saida()
    {
        var console = new GitStation.Core.Saida.SaidaDeOperacoes { DetalharGit = true };
        var runner = new RunnerFalso(_ => RunnerFalso.Saida(128, erro: "Authorization: Bearer tokenSecreto\nFalha em https://user:senha@example.com/r?token=segredo"));
        var git = new GitExecutor(runner, new SshFixo([]), console: console);
        using var escopo = console.IniciarEscopoGit();
        await git.ExecutarBrutoAsync(Git.Em("repo").Config("http.extraHeader", "Authorization: segredoConfig")
            .Comando("push").Argumento("https://user:senha@example.com/r?token=segredo"));

        console.Texto().Should().Contain("git push https://example.com/r").And.Contain("código 128")
            .And.NotContain("tokenSecreto").And.NotContain("segredoConfig").And.NotContain("senha").And.NotContain("token=segredo");
    }

    [Fact]
    public async Task Junta_as_variaveis_de_ssh_e_as_do_git_valem_mais()
    {
        var runner = new RunnerFalso();
        var ssh = new SshFixo(new() { ["GIT_SSH"] = "plink", ["GIT_PAGER"] = "less" });

        await new GitExecutor(runner, ssh).ExecutarAsync(Git.Em("r").Comando("fetch"));

        runner.Comandos.Single().Ambiente.Should().Contain("GIT_SSH", "plink").And.Contain("GIT_PAGER", "cat");
    }

    [Fact]
    public async Task Timeout_padrao_e_o_do_GitArgs_quando_informado()
    {
        var runner = new RunnerFalso();
        var git = new GitExecutor(runner, new SshFixo([]));

        await git.ExecutarAsync(Git.Em("r").Comando("a"));
        await git.ExecutarAsync(Git.Em("r").Comando("b").ComTimeout(TimeSpan.FromSeconds(9)));

        runner.Comandos[0].Timeout.Should().Be(TimeSpan.FromMinutes(5));
        runner.Comandos[1].Timeout.Should().Be(TimeSpan.FromSeconds(9));
    }

    [Theory]
    [InlineData("fatal: not a git repository (or any of the parent directories): .git", "Pasta não é um repositório Git")]
    [InlineData("git@github.com: Permission denied (publickey).", "Chave SSH recusada")]
    [InlineData("fatal: Could not resolve host: github.com", "Sem conexão com o remoto")]
    [InlineData("ssh: Could not resolve hostname: getaddrinfo: atch", "Configuração de SSH incompatível")]
    public async Task Classifica_erros_conhecidos(string stderr, string causa)
    {
        var git = new GitExecutor(new RunnerFalso(_ => RunnerFalso.Saida(128, erro: stderr)), new SshFixo([]));

        var r = await git.ExecutarAsync(Git.Em("r").Comando("fetch"));

        r.EhOk.Should().BeFalse();
        r.Erro.Causa.Should().Be(causa);
        r.Erro.AcaoSugerida.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Erro_desconhecido_carrega_o_texto_do_git()
    {
        var git = new GitExecutor(new RunnerFalso(_ => RunnerFalso.Saida(1, erro: "algo estranho")), new SshFixo([]));

        var r = await git.ExecutarAsync(Git.Em("r").Comando("gc"));

        r.Erro.Causa.Should().Be("git gc falhou (código 1)");
        r.Erro.Explicacao.Should().Be("algo estranho");
    }

    [Fact]
    public async Task Git_em_repositorio_real_devolve_a_branch_e_o_erro_fora_de_repositorio()
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = GitDeTeste.Criar();

        var ok = await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("rev-parse").Opcao("--abbrev-ref").Argumento("HEAD"));
        var fora = await git.ExecutarAsync(Git.Em(repo.Raiz).Comando("rev-parse").Argumento("HEAD"));

        ok.Valor.Texto.Trim().Should().Be("main");
        fora.EhOk.Should().BeFalse();
        fora.Erro.Causa.Should().Be("Pasta não é um repositório Git");
    }

    [Fact]
    public async Task Git_nao_instalado_vira_erro_com_acao()
    {
        var git = new GitExecutor(new ProcessoRunner(), new SshFixo([]), "git-que-nao-existe-xyz");

        var r = await git.ExecutarAsync(Git.Em(Path.GetTempPath()).Comando("status"));

        r.Erro.Causa.Should().Be("Git indisponível");
    }
}
