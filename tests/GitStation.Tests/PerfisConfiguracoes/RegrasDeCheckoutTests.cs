using GitStation.Core.Armazenamento;
using GitStation.Core.Configuracoes;

namespace GitStation.Tests.PerfisConfiguracoes;

public class RegrasDeCheckoutTests
{
    [Fact]
    public void Desligar_regra_ativa_sem_alinhamentos_pode_ser_salvo()
    {
        var memoria = new ConfiguracoesEmMemoria(new() { RegraDeCheckout = RegraDeCheckout.Com(true, []) });
        var servico = new ServicoDeConfiguracoes(memoria);
        var desligada = servico.Atual.RegraDeCheckout with { Ligada = false };

        servico.Salvar(servico.Atual with { RegraDeCheckout = desligada }).EhOk.Should().BeTrue();
        memoria.Carregar().Valor.RegraDeCheckout.Ligada.Should().BeFalse();
    }

    sealed class ConfiguracoesEmMemoria(ConfiguracoesGerais atual) : IArmazenamento<ConfiguracoesGerais>
    {
        public string Arquivo => "";
        public Resultado<ConfiguracoesGerais> Carregar() => Resultado.Ok(atual);

        public Resultado<Nada> Salvar(ConfiguracoesGerais dados)
        {
            atual = dados;
            return Resultado.Ok();
        }
    }

    [Fact]
    public void Configuracao_antiga_de_uma_regra_continua_valendo_como_a_primeira_da_lista()
    {
        var antiga = new RegraDeCheckout { Ligada = true, Origens = ["loja-core"], GrupoDestino = "framework-web" };

        antiga.Todos.Should().ContainSingle().Which.GrupoDestino.Should().Be("framework-web");
        antiga.DaOrigem("LOJA-CORE").Should().NotBeNull();
        antiga.UsaGrupo("framework-web").Should().BeTrue();
        antiga.Validar().Should().BeNull();
    }

    [Fact]
    public void Lista_nova_ignora_os_campos_antigos_e_acha_a_regra_pela_origem()
    {
        var regra = RegraDeCheckout.Com(true,
        [
            new AlinhamentoDeGrupo { Nome = "Web", Origens = ["loja-core", "loja-web"], GrupoDestino = "framework-web" },
            new AlinhamentoDeGrupo { Nome = "App", Origens = ["loja-app"], GrupoDestino = "framework-app" },
        ]);

        regra.Origens.Should().BeEmpty();
        regra.DaOrigem("loja-app")!.Nome.Should().Be("App");
        regra.DaOrigem("loja-web")!.Nome.Should().Be("Web");
        regra.DaOrigem("outro").Should().BeNull();
        regra.Validar().Should().BeNull();
    }

    [Fact]
    public void Projeto_origem_de_duas_regras_e_recusado()
    {
        var regra = RegraDeCheckout.Com(true,
        [
            new AlinhamentoDeGrupo { Nome = "Web", Origens = ["loja-core"], GrupoDestino = "framework-web" },
            new AlinhamentoDeGrupo { Nome = "App", Origens = ["Loja-Core"], GrupoDestino = "framework-app" },
        ]);

        regra.Validar()!.Causa.Should().Contain("loja-core").And.Contain("Web").And.Contain("App");
    }

    [Fact]
    public void Ligada_sem_regras_ou_com_regra_incompleta_e_recusada()
    {
        RegraDeCheckout.Com(true, []).Validar().Should().NotBeNull();
        RegraDeCheckout.Com(true, [new AlinhamentoDeGrupo { Nome = "App", Origens = ["loja-app"] }]).Validar()!.Causa.Should().Contain("App");
        RegraDeCheckout.Com(false, []).Validar().Should().BeNull();
    }
}
