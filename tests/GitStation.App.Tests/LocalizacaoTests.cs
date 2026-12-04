using System.Globalization;
using System.IO;
using System.Resources;
using System.Collections;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class LocalizacaoTests
{
    [Fact]
    public void Ingles_tem_os_mesmos_recursos_da_interface_em_portugues()
    {
        var catalogo = new ResourceManager("GitStation.App.Localizacao.Textos", typeof(Textos).Assembly);
        var portugues = catalogo.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var ingles = catalogo.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, false)!;
        var chaves = portugues.Cast<DictionaryEntry>().Select(entrada => (string)entrada.Key);
        ingles.Cast<DictionaryEntry>().Select(entrada => (string)entrada.Key).Should().BeEquivalentTo(chaves);
    }

    [Theory]
    [InlineData("pt-BR", "Configurações", "3 de 10 commits")]
    [InlineData("en", "Settings", "3 of 10 commits")]
    [InlineData("en-GB", "Settings", "3 of 10 commits")]
    [InlineData("fr", "Configurações", "3 de 10 commits")]
    public void Recursos_localizam_texto_e_formatos_com_recuo_para_portugues(string cultura, string titulo, string contagem)
    {
        var anterior = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultura);
            new TextoExtension("Configuracoes").ProvideValue(null!).Should().Be(titulo);
            Textos.Formatar("ContagemCommitsFiltrados", 3, 10).Should().Be(contagem);
        }
        finally
        {
            CultureInfo.CurrentUICulture = anterior;
        }
    }

    [Fact]
    public void Preferencia_antiga_ou_idioma_desconhecido_usa_portugues_e_ingles_persiste()
    {
        var antiga = JsonSerializer.Deserialize<PreferenciasDeAparencia>("{}")!;
        IdiomasDaInterface.Buscar(antiga.IdiomaDaInterface).Codigo.Should().Be("pt-BR");
        IdiomasDaInterface.Buscar("desconhecido").Codigo.Should().Be("pt-BR");
        var exportada = JsonSerializer.Serialize(antiga with { IdiomaDaInterface = "en" });
        var nova = JsonSerializer.Deserialize<PreferenciasDeAparencia>(exportada)!;
        IdiomasDaInterface.Buscar(nova.IdiomaDaInterface).Codigo.Should().Be("en");
    }

    [Theory]
    [InlineData("pt-BR", "Comparação de arquivos")]
    [InlineData("en", "File comparison")]
    public void Monaco_recebe_o_idioma_e_os_textos_do_app_antes_de_abrir_a_pagina(string cultura, string comparacao)
    {
        var anterior = CultureInfo.CurrentUICulture;
        const string prefixo = "globalThis.gitstationLocalizacao = ";
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultura);
            var script = PonteMonaco.PrepararLocalizacao();
            script.Should().StartWith(prefixo).And.EndWith(";");
            using var dados = JsonDocument.Parse(script[prefixo.Length..^1]);
            dados.RootElement.GetProperty("idioma").GetString().Should().Be(cultura);
            dados.RootElement.GetProperty("textos").GetProperty("MonacoComparacao").GetString().Should().Be(comparacao);
        }
        finally
        {
            CultureInfo.CurrentUICulture = anterior;
        }
    }

    [Fact]
    public void Seletor_de_idioma_grava_a_escolha_e_a_tela_reaberta_exibe_os_recursos_em_ingles()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var anterior = CultureInfo.CurrentUICulture;
            var pasta = Directory.CreateTempSubdirectory("gitstation-idiomas-");
            try
            {
                WpfDeTeste.CarregarRecursosDoApp();
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt-BR");
                var dados = new PastaDeDados(pasta.FullName);
                using (var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados))
                {
                    servicos.GetRequiredService<IServicoDeTema>().Iniciar();
                    var combo = SeletorDeIdioma(servicos);
                    await Dispatcher.Yield(DispatcherPriority.Loaded);
                    AutomationProperties.GetName(combo).Should().Be("Idioma da interface");
                    combo.SelectedItem.Should().Be(IdiomasDaInterface.Buscar("pt-BR"));
                    combo.SetCurrentValue(ComboBox.SelectedItemProperty, IdiomasDaInterface.Buscar("en"));
                    await Dispatcher.Yield(DispatcherPriority.Loaded);
                }

                using var reaberto = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados);
                var idioma = reaberto.GetRequiredService<IPreferenciasDeAparencia>().Valor.IdiomaDaInterface;
                idioma.Should().Be("en");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(idioma!);
                reaberto.GetRequiredService<IServicoDeTema>().Iniciar();
                var seletor = SeletorDeIdioma(reaberto);
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                AutomationProperties.GetName(seletor).Should().Be("Interface language");
                seletor.SelectedItem.Should().Be(IdiomasDaInterface.Buscar("en"));
            }
            finally
            {
                CultureInfo.CurrentUICulture = anterior;
                pasta.Delete(recursive: true);
            }
        });
    }

    static ComboBox SeletorDeIdioma(IServiceProvider servicos)
    {
        var tela = new PainelDeAparencia { DataContext = servicos.GetRequiredService<PersonalizacaoViewModel>() };
        return (ComboBox)tela.FindName("IdiomaDaInterface");
    }
}
