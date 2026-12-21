using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed partial class PainelDeHistoricoTests
{
    [Fact]
    public void Tag_criada_durante_a_expansao_reinicia_sem_publicar_o_lote_antigo()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            await painel.CarregarAsync("volume", merges: true);
            var marcada = painel.Visao!.Cast<LinhaDeCommit>().First();
            marcada.Marcado = true;
            painel.Selecionada = marcada;
            git.DepoisDaPagina = () => RodarPaginacaoAsync(git,
                Git.Em(repo.Caminho).Comando("update-ref").Argumento("refs/tags/nova").Argumento("volume"));
            var tamanhosPublicados = new List<int>();
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PainelDeHistorico.Visao) && painel.Visao is { } visao)
                    tamanhosPublicados.Add(visao.Cast<LinhaDeCommit>().Count());
            };

            await painel.CarregarMaisAsync();

            var integral = (await leitor.LerAsync(repo.Caminho, "volume")).Valor;
            ConferirTrecho(painel, integral.Take(300).ToArray());
            tamanhosPublicados.Should().Equal(300);
            painel.Selecionada!.Commit.Hash.Should().Be(marcada.Commit.Hash);
            painel.Selecionada.Marcado.Should().BeTrue();
            integral[0].Refs.Should().Contain("tag: nova");
        });
    }

    [Fact]
    public void Troca_de_HEAD_simbolico_no_mesmo_commit_atualiza_a_decoracao()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            await RodarPaginacaoAsync(git, Git.Em(repo.Caminho).Comando("update-ref").Argumento("refs/heads/gemea").Argumento("volume"));
            await RodarPaginacaoAsync(git, Git.Em(repo.Caminho).Comando("symbolic-ref").Argumento("HEAD").Argumento("refs/heads/volume"));
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            await painel.CarregarAsync("HEAD", merges: true);
            painel.Visao!.Cast<LinhaDeCommit>().First().Refs.Should().Contain("HEAD -> volume");
            await painel.CarregarMaisAsync();
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(600);

            await RodarPaginacaoAsync(git, Git.Em(repo.Caminho).Comando("symbolic-ref").Argumento("HEAD").Argumento("refs/heads/gemea"));
            await painel.CarregarMaisAsync();

            var integral = (await leitor.LerAsync(repo.Caminho, "HEAD")).Valor;
            ConferirTrecho(painel, integral.Take(300).ToArray());
            integral[0].Refs.Should().Contain("HEAD -> gemea");
            git.LeiturasDaOrdem.Should().Be(1);
            git.RegistrosPorPagina.Should().Equal(301, 300, 301);
        });
    }

    [Fact]
    public void Falha_ao_revalidar_refs_apos_ler_pagina_preserva_recorte_e_permite_tentar_novamente()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            var todos = (await leitor.LerAsync(repo.Caminho, "volume")).Valor;
            await painel.CarregarAsync("volume", merges: true);
            git.DepoisDaPagina = () => { git.FalharProximaFotografia = true; return Task.CompletedTask; };

            await painel.CarregarMaisAsync();
            painel.Status.Should().Contain(GitDaPaginacao.FalhaSimulada);
            painel.PodeCarregarMais.Should().BeTrue();
            ConferirTrecho(painel, todos.Take(300).ToArray());

            await painel.CarregarMaisAsync();
            ConferirTrecho(painel, todos.Take(600).ToArray());
        });
    }
}
