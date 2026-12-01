using System.IO;
using GitStation.App.Modulos.JanelaPrincipal;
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
            const string caminhoDoProjeto = @"C:\projetos\core";
            remetente.Salvar(new()
            {
                Git = new() { FetchMinutos = 30 },
                Ssh = new() { ChavePpk = "chave-da-origem.ppk" },
                RegraDeCheckout = RegraDeCheckout.Com(true, [new() { Origens = ["loja-web"], ProjetoDestino = caminhoDoProjeto }]),
            }).EhOk.Should().BeTrue();
            var catalogo = new CatalogoDeProjetos
            {
                Repositorios = [caminhoDoProjeto],
                Grupos = [new("framework", "Framework") { Projetos = [caminhoDoProjeto] }],
            };
            var projetosDaOrigem = new Armazenamento<CatalogoDeProjetos>(origem, "projetos");
            projetosDaOrigem.Salvar(catalogo.DefinirFonteDaVersao(caminhoDoProjeto, new("pom.xml", "version"))).EhOk.Should().BeTrue();
            var projetosDoDestino = new Armazenamento<CatalogoDeProjetos>(destino, "projetos");
            File.WriteAllText(Path.Combine(origem.Caminho, "credenciais.json"), "token-privado");
            var painelOrigem = new Armazenamento<PreferenciasDaJanela>(origem, PreferenciasDaJanela.Nome);
            var painelDestino = new Armazenamento<PreferenciasDaJanela>(destino, PreferenciasDaJanela.Nome);
            File.WriteAllText(painelOrigem.Arquivo, """{"versao":1,"dados":{"editorExternoDiff":"editor-origem.exe","larguraDaListaDiff":322}}""");
            var receptor = new Armazenamento<ConfiguracoesGerais>(destino, "configuracoes");
            receptor.Salvar(new() { Ssh = new() { ChavePpk = "chave-do-destino.ppk" } }).EhOk.Should().BeTrue();
            var original = File.ReadAllBytes(receptor.Arquivo);
            var protecao = Path.Combine(destino.Caminho, "protecao.json");
            File.WriteAllText(protecao, "arquivo de outra seção");

            new TransferenciaDeConfiguracoes(origem).Exportar(formato, TransferenciaDeConfiguracoes.Secoes).EhOk.Should().BeTrue();
            File.ReadAllText(formato).Should().NotContain("chave-da-origem.ppk").And.NotContain("token-privado").And.NotContain("editor-origem.exe");
            var lido = TransferenciaDeConfiguracoes.Ler(formato).Valor;
            TransferenciaDeConfiguracoes.Disponiveis(lido).Should().Equal(TransferenciaDeConfiguracoes.Projetos, TransferenciaDeConfiguracoes.Git, TransferenciaDeConfiguracoes.Janela);

            var recebimento = new TransferenciaDeConfiguracoes(destino);
            recebimento.Agendar(lido, [TransferenciaDeConfiguracoes.Git]).EhOk.Should().BeTrue();
            receptor.Carregar().Valor.Git.FetchMinutos.Should().Be(10);
            var backup = recebimento.AplicarPendente().Valor;
            File.ReadAllBytes(Path.Combine(backup!, "configuracoes.json")).Should().Equal(original);
            receptor.Carregar().Valor.Git.FetchMinutos.Should().Be(30);
            receptor.Carregar().Valor.RegraDeCheckout.Todos.Should().ContainSingle().Which.ProjetoDestino.Should().Be(caminhoDoProjeto);
            receptor.Carregar().Valor.Ssh.ChavePpk.Should().Be("chave-do-destino.ppk");
            File.ReadAllText(protecao).Should().Be("arquivo de outra seção");
            recebimento.TemPendente.Should().BeFalse();
            recebimento.Agendar(lido, [TransferenciaDeConfiguracoes.Janela]).EhOk.Should().BeTrue();
            recebimento.AplicarPendente().EhOk.Should().BeTrue();
            painelDestino.Carregar().Valor.LarguraDaListaDiff.Should().Be(322);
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
    public void Aparencia_protecao_e_tema_privado_sobrevivem_a_transferencia()
    {
        var raiz = Directory.CreateTempSubdirectory("gitstation-tema-");
        try
        {
            var origem = new PastaDeDados(Path.Combine(raiz.FullName, "origem"));
            var destino = new PastaDeDados(Path.Combine(raiz.FullName, "destino"));
            var tema = new Tema.TemaPrivado("meu", "Meu", "claro", true, "#324253", "#987654", "#567890", "#5588ff", "origem.png");
            new Armazenamento<Tema.ArquivoDeTemasPrivados>(origem, "temas-privados").Salvar(new([tema]));
            new Armazenamento<Tema.PreferenciasDeTema>(origem, "tema").Salvar(new("meu"));
            new Armazenamento<Core.Personalizacao.PreferenciasDeAparencia>(origem, "aparencia").Salvar(new() { TamanhoDoEditor = 19 });
            new Armazenamento<Core.Protecao.ConfigDeProtecao>(origem, "protecao").Salvar(new() { ValidarCommit = true });
            var temas = new Armazenamento<Tema.ArquivoDeTemasPrivados>(destino, "temas-privados");
            temas.Salvar(new([tema with { Emblema = "destino.png" }]));
            var arquivo = Path.Combine(raiz.FullName, "backup.json");
            new TransferenciaDeConfiguracoes(origem).Exportar(arquivo, TransferenciaDeConfiguracoes.Secoes).EhOk.Should().BeTrue();
            File.ReadAllText(arquivo).Should().NotContain("origem.png");
            var transferencia = new TransferenciaDeConfiguracoes(destino);
            transferencia.Agendar(TransferenciaDeConfiguracoes.Ler(arquivo).Valor, TransferenciaDeConfiguracoes.Secoes).EhOk.Should().BeTrue();
            transferencia.AplicarPendente().EhOk.Should().BeTrue();
            temas.Carregar().Valor.Temas.Single().Emblema.Should().Be("destino.png");
            new Armazenamento<Tema.PreferenciasDeTema>(destino, "tema").Carregar().Valor.TemaId.Should().Be("meu");
            new Armazenamento<Core.Personalizacao.PreferenciasDeAparencia>(destino, "aparencia").Carregar().Valor.TamanhoDoEditor.Should().Be(19);
            new Armazenamento<Core.Protecao.ConfigDeProtecao>(destino, "protecao").Carregar().Valor.ValidarCommit.Should().BeTrue();
        }
        finally { raiz.Delete(recursive: true); }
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
