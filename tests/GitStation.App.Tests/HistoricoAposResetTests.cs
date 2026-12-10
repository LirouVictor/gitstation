using System.IO;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Armazenamento;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Operacoes.Reset;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class HistoricoAposResetTests
{
    [Theory]
    [InlineData(ModoDeReset.Soft, true)]
    [InlineData(ModoDeReset.Mixed, true)]
    [InlineData(ModoDeReset.Hard, true)]
    [InlineData(ModoDeReset.Hard, false)]
    public void O_historico_aberto_acompanha_o_reset_confirmado_e_preserva_os_filtros(ModoDeReset modo, bool confirmar)
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("arquivo.txt", "base\n", "TAREFA-123 base");
        var destino = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("arquivo.txt", "mudança\n", "TAREFA-123 posterior");
        var anterior = repo.Rodar("rev-parse", "HEAD");
        var projeto = repo.ComoProjeto();

        ComModelo(repo.Raiz, modo, confirmar, async (modelo, reset) =>
        {
            modelo.ConsultarProjeto(projeto);
            modelo.Texto = "TAREFA-123";
            modelo.Autor = "Teste";
            modelo.MostrarMerges = false;
            await modelo.CarregarAsync();
            var painel = modelo.Paineis[0];
            Assuntos(painel).Should().Equal("TAREFA-123 posterior", "TAREFA-123 base");
            var visaoAntes = painel.Visao;

            await reset.AbrirAsync(projeto, destino);

            (await Task.Run(() => repo.Rodar("rev-parse", "HEAD"))).Should().Be(confirmar ? destino : anterior);
            if (confirmar) await EsperarAsync(() => Assuntos(painel).SequenceEqual(["TAREFA-123 base"]));
            else painel.Visao.Should().BeSameAs(visaoAntes);
            (modelo.Texto, modelo.Autor, modelo.Escopo, modelo.MostrarMerges).Should().Be(("TAREFA-123", "Teste", "HEAD", false));
            if (confirmar && modo == ModoDeReset.Hard)
                (await Task.Run(() => repo.Rodar("for-each-ref", "--format=%(objectname)", "refs/heads/backup/"))).Should().Be(anterior);
        });
    }

    [Fact]
    public void Uma_aba_oculta_rele_a_ponta_quando_volta_a_ser_selecionada()
    {
        using var repo = RepositorioDescartavel.Criar();
        using var outro = RepositorioDescartavel.Criar();
        var destino = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("arquivo.txt", "mudança\n", "posterior à ponta original");
        var projeto = repo.ComoProjeto();

        ComModelo(repo.Raiz, ModoDeReset.Mixed, confirmar: true, async (modelo, reset) =>
        {
            modelo.ConsultarProjetos([projeto, outro.ComoProjeto("outro")]);
            await modelo.CarregarAsync();
            var painel = modelo.Paineis[0];
            Assuntos(painel).Should().Contain("posterior à ponta original");
            modelo.PainelAtual = modelo.Paineis[1];
            await EsperarAsync(() => modelo.Paineis[1].Visao is not null);
            var outraVisao = modelo.Paineis[1].Visao;

            await reset.AbrirAsync(projeto);

            modelo.Paineis[1].Visao.Should().BeSameAs(outraVisao);
            modelo.PainelAtual = painel;
            await EsperarAsync(() => Assuntos(painel).SequenceEqual(["Commit inicial"]));
        }, destinoPorDialogo: destino);
    }

    static string[] Assuntos(PainelDeHistorico painel) => painel.Visao?.Cast<LinhaDeCommit>().Select(l => l.Assunto).ToArray() ?? [];

    static async Task EsperarAsync(Func<bool> condicao)
    {
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!condicao()) await Task.Delay(30, prazo.Token);
    }

    static void ComModelo(string raiz, ModoDeReset modo, bool confirmar, Func<JanelaCherryPickViewModel, AcoesDeReset, Task> testar,
        string? destinoPorDialogo = null)
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(raiz, "dados-app")));
            var git = GitDeTeste.Criar();
            var dialogos = new DialogosFalsos { RespostaDaConfirmacao = confirmar };
            var resposta = new RespostaDeFormulario();
            resposta.Textos["modo"] = modo.ToString();
            if (destinoPorDialogo is not null) resposta.Textos["destino"] = destinoPorDialogo;
            var janelas = new JanelasFalsas { RespostaDoDialogo = resposta };
            using var coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), new SaidaDeOperacoes());
            var acoes = ActivatorUtilities.CreateInstance<AcoesGit>(servicos, coordenador, janelas);
            var operacao = new ResetEmProjeto(new ProjetosEmMemoria(), dialogos, coordenador, git, new ConsultasGit(git));
            var reset = new AcoesDeReset(acoes, operacao, coordenador, janelas, dialogos, servicos.GetRequiredService<ControlarOperacaoEmAndamento>());
            using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos, coordenador, reset,
                new LeitorDeHistorico(git), new LeitorDeDetalhes(git), new SugestoesDeBranches(git));
            await testar(modelo, reset);
        });
    }
}
