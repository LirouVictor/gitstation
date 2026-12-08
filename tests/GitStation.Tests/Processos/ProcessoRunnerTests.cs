namespace GitStation.Tests.Processos;

public class ProcessoRunnerTests
{
    readonly ProcessoRunner _runner = new();

    static ComandoProcesso Cmd(string script, TimeSpan? timeout = null, IReadOnlyDictionary<string, string?>? ambiente = null, byte[]? entrada = null) =>
        new("cmd.exe", ["/c", script], null, ambiente, timeout, entrada);

    [Fact]
    public async Task Captura_saida_erro_e_codigo()
    {
        var saida = await _runner.ExecutarAsync(Cmd("echo ola& echo falha 1>&2& exit /b 3"));

        saida.CodigoDeSaida.Should().Be(3);
        saida.Texto.Trim().Should().Be("ola");
        saida.TextoErro.Trim().Should().Be("falha");
        saida.Sucesso.Should().BeFalse();
    }

    [Fact]
    public async Task Devolve_bytes_sem_alterar()
    {
        var saida = await _runner.ExecutarAsync(Cmd("echo abc"));

        saida.Saida.Should().Equal("abc\r\n"u8.ToArray());
    }

    [Fact]
    public async Task Timeout_mata_o_processo_e_marca_expirou()
    {
        var saida = await _runner.ExecutarAsync(Cmd("ping -n 30 127.0.0.1 >nul", TimeSpan.FromMilliseconds(300)));

        saida.Expirou.Should().BeTrue();
        saida.Cancelado.Should().BeFalse();
        saida.Sucesso.Should().BeFalse();
        saida.Duracao.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Cancelamento_mata_o_processo_e_marca_cancelado()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var saida = await _runner.ExecutarAsync(Cmd("ping -n 30 127.0.0.1 >nul"), cts.Token);

        saida.Cancelado.Should().BeTrue();
        saida.Expirou.Should().BeFalse();
        saida.Duracao.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Cancelar_encerra_o_processo_ja_no_Cancel_e_solta_a_pasta_de_trabalho()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-pasta-de-trabalho-").FullName;
        try
        {
            using var cts = new CancellationTokenSource();
            var execucao = _runner.ExecutarAsync(new ComandoProcesso("cmd.exe", ["/c", "ping -n 30 127.0.0.1 >nul"], pasta), cts.Token);
            await Task.Delay(500);
            EmUso(pasta).Should().BeTrue("o processo tem a pasta como pasta de trabalho");

            // Sem esperar a execução: quem cancela (o app fechando) pode não ter mais quem rode a continuação do await.
            cts.Cancel();
            // O Windows solta a pasta quando o processo termina de sair, alguns milissegundos depois do kill. A espera é
            // feita sem aguardar a execução, então quem soltou foi o Cancel(), não o fim do await.
            for (var i = 0; i < 40 && EmUso(pasta); i++) Thread.Sleep(50);
            EmUso(pasta).Should().BeFalse("o Cancel() já encerrou o processo e a árvore dele");

            (await execucao).Cancelado.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    // Renomear a pasta falha enquanto algum processo a tem como pasta de trabalho.
    static bool EmUso(string pasta)
    {
        try
        {
            Directory.Move(pasta, pasta + "-x");
            Directory.Move(pasta + "-x", pasta);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    [Fact]
    public async Task Ambiente_define_e_remove_variaveis()
    {
        Environment.SetEnvironmentVariable("GITSTATION_TESTE_REMOVER", "x");
        var ambiente = new Dictionary<string, string?> { ["GITSTATION_TESTE_DEFINIR"] = "valor", ["GITSTATION_TESTE_REMOVER"] = null };

        var saida = await _runner.ExecutarAsync(Cmd("echo [%GITSTATION_TESTE_DEFINIR%][%GITSTATION_TESTE_REMOVER%]", ambiente: ambiente));

        saida.Texto.Trim().Should().Be("[valor][%GITSTATION_TESTE_REMOVER%]");
    }

    [Fact]
    public async Task Envia_entrada_padrao()
    {
        var saida = await _runner.ExecutarAsync(Cmd("findstr .", entrada: "linha de entrada\r\n"u8.ToArray()));

        saida.Texto.Trim().Should().Be("linha de entrada");
    }

    [Fact]
    public async Task Programa_inexistente_nao_lanca_e_explica()
    {
        var saida = await _runner.ExecutarAsync(new ComandoProcesso("programa-que-nao-existe-xyz", []));

        saida.FalhaAoIniciar.Should().Contain("programa-que-nao-existe-xyz");
        saida.Sucesso.Should().BeFalse();
    }

    [Fact]
    public async Task Argumentos_com_espacos_e_aspas_chegam_inteiros()
    {
        var saida = await _runner.ExecutarAsync(new ComandoProcesso("cmd.exe", ["/c", "echo", "a b", "c"]));

        saida.Texto.Trim().Should().Be("\"a b\" c", "o argumento com espaço chega como um só (o cmd imprime as aspas)");
    }
}
