using System.IO;
using GitStation.App.Modulos.Configuracoes;
using GitStation.Core.Armazenamento;
using GitStation.Core.Configuracoes;
using GitStation.Core.Projetos;

namespace GitStation.App.Tests;

public sealed class TransferenciaDeConfiguracoesTests
{
    [Fact]
    public void Transfere_preferencias_escolhidas_preserva_caminhos_locais_e_guarda_backup()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-transferencia-");
        try
        {
            var origem = new PastaDeDados(Path.Combine(pasta.FullName, "origem"));
            var destino = new PastaDeDados(Path.Combine(pasta.FullName, "destino"));
            var formato = Path.Combine(pasta.FullName, "backup.json");
            var remetente = new Armazenamento<ConfiguracoesGerais>(origem, "configuracoes");
            remetente.Salvar(new()
            {
                Git = new() { FetchMinutos = 30 },
                Ssh = new() { ChavePpk = "chave-da-origem.ppk" },
            }).EhOk.Should().BeTrue();
            const string caminhoDoProjeto = @"C:\projetos\core";
            var catalogo = new CatalogoDeProjetos
            {
                Repositorios = [caminhoDoProjeto],
                Grupos = [new("framework", "Framework") { Projetos = [caminhoDoProjeto] }],
            };
            var projetosDaOrigem = new Armazenamento<CatalogoDeProjetos>(origem, "projetos");
            projetosDaOrigem.Salvar(catalogo.DefinirFonteDaVersao(caminhoDoProjeto, new("pom.xml", "version"))).EhOk.Should().BeTrue();
            var projetosDoDestino = new Armazenamento<CatalogoDeProjetos>(destino, "projetos");
            File.WriteAllText(Path.Combine(origem.Caminho, "credenciais.json"), "token-privado");
            var receptor = new Armazenamento<ConfiguracoesGerais>(destino, "configuracoes");
            receptor.Salvar(new() { Ssh = new() { ChavePpk = "chave-do-destino.ppk" } }).EhOk.Should().BeTrue();
            var original = File.ReadAllBytes(receptor.Arquivo);
            var protecao = Path.Combine(destino.Caminho, "protecao.json");
            File.WriteAllText(protecao, "arquivo de outra seção");

            new TransferenciaDeConfiguracoes(origem).Exportar(formato, TransferenciaDeConfiguracoes.Secoes).EhOk.Should().BeTrue();
            File.ReadAllText(formato).Should().NotContain("chave-da-origem.ppk").And.NotContain("token-privado");
            var lido = TransferenciaDeConfiguracoes.Ler(formato).Valor;
            TransferenciaDeConfiguracoes.Disponiveis(lido).Should().Equal(TransferenciaDeConfiguracoes.Projetos, TransferenciaDeConfiguracoes.Git);

            var recebimento = new TransferenciaDeConfiguracoes(destino);
            recebimento.Agendar(lido, [TransferenciaDeConfiguracoes.Git]).EhOk.Should().BeTrue();
            receptor.Carregar().Valor.Git.FetchMinutos.Should().Be(10);
            var backup = recebimento.AplicarPendente().Valor;
            File.ReadAllBytes(Path.Combine(backup!, "configuracoes.json")).Should().Equal(original);
            receptor.Carregar().Valor.Git.FetchMinutos.Should().Be(30);
            receptor.Carregar().Valor.Ssh.ChavePpk.Should().Be("chave-do-destino.ppk");
            File.ReadAllText(protecao).Should().Be("arquivo de outra seção");
            recebimento.TemPendente.Should().BeFalse();
            projetosDoDestino.Carregar().EhOk.Should().BeFalse();

            recebimento.Agendar(lido, [TransferenciaDeConfiguracoes.Projetos]).EhOk.Should().BeTrue();
            recebimento.CancelarPendente().EhOk.Should().BeTrue();
            recebimento.AplicarPendente().Valor.Should().BeNull();
            recebimento.Agendar(lido, [TransferenciaDeConfiguracoes.Projetos]).EhOk.Should().BeTrue();
            recebimento.AplicarPendente().EhOk.Should().BeTrue();
            var projetosImportados = projetosDoDestino.Carregar().Valor;
            projetosImportados.Grupos.Should().ContainSingle(g => g.Nome == "Framework");
            projetosImportados.FontesDeVersao[caminhoDoProjeto].Should().Be(new FonteDaVersao("pom.xml", "version"));
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }

    [Fact]
    public void Backup_antigo_com_perfis_ainda_e_aceito_e_os_perfis_sao_ignorados()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-transferencia-");
        try
        {
            var arquivo = Path.Combine(pasta.FullName, "backup.json");
            File.WriteAllText(arquivo, System.Text.Json.JsonSerializer.Serialize(new
            {
                formato = "gitstation-configuracoes",
                versao = 1,
                configuracoes = new Dictionary<string, object> { ["perfis"] = new { perfis = Array.Empty<object>() }, [PreferenciasDaJanelaNome] = new { } },
            }));

            var lido = TransferenciaDeConfiguracoes.Ler(arquivo);

            lido.EhOk.Should().BeTrue();
            lido.Valor.Configuracoes.Keys.Should().Equal(PreferenciasDaJanelaNome);
            TransferenciaDeConfiguracoes.Disponiveis(lido.Valor).Should().Equal(TransferenciaDeConfiguracoes.Janela);
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }

    const string PreferenciasDaJanelaNome = GitStation.App.Modulos.JanelaPrincipal.PreferenciasDaJanela.Nome;

    [Theory]
    [InlineData(2, "configuracoes")]
    [InlineData(1, "credenciais")]
    public void Rejeita_versao_incompativel_ou_secao_desconhecida(int versao, string nome)
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-transferencia-");
        try
        {
            var arquivo = Path.Combine(pasta.FullName, "backup.json");
            File.WriteAllText(arquivo, System.Text.Json.JsonSerializer.Serialize(new
            {
                formato = "gitstation-configuracoes",
                versao,
                configuracoes = new Dictionary<string, object> { [nome] = new { } },
            }));
            TransferenciaDeConfiguracoes.Ler(arquivo).EhOk.Should().BeFalse();
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }
}
