using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>Fonte do editor: lista de monoespaçadas, mensagem ao Monaco, aviso às janelas abertas e Descartar das Configurações.</summary>
public sealed class FonteDoEditorNaTelaTests
{
    [Fact]
    public void Zoom_do_explorador_e_local_e_volta_ao_tamanho_base()
    {
        WpfDeTeste.Executar(() =>
        {
            var editor = new ICSharpCode.AvalonEdit.TextEditor();
            var outroEditor = new ICSharpCode.AvalonEdit.TextEditor();
            var previa = new PreviaNoTemaDoEditor(editor, new Border(), null);
            _ = new PreviaNoTemaDoEditor(outroEditor, new Border(), null);
            previa.AlterarZoom(1);
            editor.FontSize.Should().Be(FonteDoEditor.TamanhoPadrao + 1);
            outroEditor.FontSize.Should().Be(FonteDoEditor.TamanhoPadrao);
            previa.AlterarZoom(100);
            editor.FontSize.Should().Be(FonteDoEditor.TamanhoMaximo);
            previa.AlterarZoom(-1);
            editor.FontSize.Should().Be(FonteDoEditor.TamanhoMaximo - 1);
            previa.AlterarZoom(0);
            editor.FontSize.Should().Be(FonteDoEditor.TamanhoPadrao);
        });
    }

    [Fact]
    public void Reabrir_configuracoes_mantem_a_fonte_salva_selecionada()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var pasta = Directory.CreateTempSubdirectory("gitstation-fonte-selecionada-");
            try
            {
                var dados = new PastaDeDados(pasta.FullName);
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados);
                servicos.GetRequiredService<IServicoDeTema>().Iniciar();
                var preferencias = servicos.GetRequiredService<ServicoDeAparencia>();
                preferencias.Alterar(p => p with { FamiliaDoEditor = "Consolas" });

                for (var i = 0; i < 2; i++)
                {
                    var modelo = servicos.GetRequiredService<PersonalizacaoViewModel>();
                    var painel = new PainelDeAparencia { DataContext = modelo };
                    var combo = (ComboBox)painel.FindName("FonteDoEditor");
                    await Dispatcher.Yield(DispatcherPriority.Loaded);
                    combo.SelectedItem.Should().Be("Consolas");

                    modelo.CompletarFontes(["Cascadia Mono", "Courier New"]);
                    await Dispatcher.Yield(DispatcherPriority.Loaded);

                    combo.SelectedItem.Should().Be("Consolas");
                    combo.SelectionBoxItem.Should().Be("Consolas");
                    modelo.FontesDoEditor.Should().Contain("Courier New");
                    modelo.TemAlteracoes.Should().BeFalse();
                }
            }
            finally
            {
                pasta.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public async Task Lista_so_tem_monoespacadas_com_as_de_programacao_primeiro()
    {
        FontesMonoespacadas.EhMonoespacada(new FontFamily("Consolas")).Should().BeTrue();
        FontesMonoespacadas.EhMonoespacada(new FontFamily("Courier New")).Should().BeTrue();
        FontesMonoespacadas.EhMonoespacada(new FontFamily("Segoe UI")).Should().BeFalse();
        FontesMonoespacadas.EhMonoespacada(new FontFamily("Segoe MDL2 Assets")).Should().BeFalse("fonte de símbolos não é de texto");

        FontesMonoespacadas.Ordenar(["Zeta Mono", "Consolas", "Alfa Mono", "JetBrains Mono", "consolas"])
            .Should().Equal("JetBrains Mono", "Consolas", "Alfa Mono", "Zeta Mono");

        var instaladas = await FontesMonoespacadas.InstaladasAsync();
        instaladas.Should().Contain("Consolas").And.NotContain("Segoe UI").And.NotContain(n => n.StartsWith('@'));
    }

    [Fact]
    public void Monaco_recebe_a_familia_em_css_com_alternativas_tamanho_e_ligaduras()
    {
        var mensagem = JsonSerializer.SerializeToElement(PonteMonaco.MensagemDeFonte(new FonteDoEditor("JetBrains Mono", 15, true)));

        mensagem.GetProperty("familia").GetString().Should().Be("'JetBrains Mono', 'Cascadia Mono', 'Consolas', 'Courier New', monospace");
        mensagem.GetProperty("tamanho").GetInt32().Should().Be(15);
        mensagem.GetProperty("ligaduras").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void Trocar_fonte_tamanho_ou_ligaduras_avisa_as_janelas_abertas()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-fonte-");
        try
        {
            var dados = new PastaDeDados(pasta.FullName);
            var preferencias = new ServicoDePreferencias(new Armazenamento<PreferenciasDeAparencia>(dados, "aparencia", padrao: () => new PreferenciasDeAparencia()));
            var mensageiro = new WeakReferenceMessenger();
            var tema = new ServicoDeTema(new CatalogoDeTemas(), new Armazenamento<PreferenciasDeTema>(dados, "tema", padrao: () => new PreferenciasDeTema("escuro")),
                new AplicadorQueNaoFazNada(), mensageiro);
            tema.Iniciar();
            var editor = new ServicoDoTemaDoEditor(preferencias, tema, mensageiro);
            var avisos = 0;
            editor.Mudou += () => avisos++;

            preferencias.Alterar(p => p with { FamiliaDoEditor = "Consolas" });
            preferencias.Alterar(p => p with { TamanhoDoEditor = 16 });
            preferencias.Alterar(p => p with { LigadurasNoEditor = true });
            preferencias.Alterar(p => p with { Densidade = Densidade.Compacta });

            avisos.Should().Be(3, "a densidade não mexe no editor");
            editor.Fonte.Should().Be(new FonteDoEditor("Consolas", 16, true));
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }

    [Fact]
    public void Descartar_das_configuracoes_volta_tema_fonte_e_atalhos_e_salvar_confirma()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-aparencia-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var tema = servicos.GetRequiredService<IServicoDeTema>();
                tema.Iniciar();
                var modelo = servicos.GetRequiredService<PersonalizacaoViewModel>();
                var temaInicial = tema.Escolhido.Id;

                modelo.FamiliaDoEditor = "Consolas";
                modelo.TamanhoDoEditor = 17;
                modelo.TemaDoEditor = TemasDoEditor.Buscar("dracula");
                modelo.Familia = modelo.Familias.First(f => f.IdEscuro != temaInicial && f.IdClaro != temaInicial);
                modelo.TemAlteracoes.Should().BeTrue();

                modelo.Descartar();

                modelo.TemAlteracoes.Should().BeFalse();
                modelo.FamiliaDoEditor.Should().Be(FonteDoEditor.FamiliaPadrao);
                modelo.TamanhoDoEditor.Should().Be(FonteDoEditor.TamanhoPadrao);
                modelo.TemaDoEditor.Id.Should().Be(TemasDoEditor.IdPadrao);
                tema.Escolhido.Id.Should().Be(temaInicial);

                modelo.TamanhoDoEditor = 15;
                modelo.MarcarComoSalvo();
                modelo.Descartar();
                modelo.TamanhoDoEditor.Should().Be(15, "depois de salvar, descartar não desfaz o que foi salvo");
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Comando_de_personalizacao_e_ctrl_virgula_abrem_as_configuracoes_na_aparencia()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-comando-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janelas = new TestKit.JanelasFalsas();
                var catalogo = new Core.Comandos.CatalogoDeComandos();
                new PersonalizacaoModulo(janelas, servicos.GetRequiredService<ServicoDeAparencia>()).Registrar(catalogo);
                var comando = catalogo.Todos.Single(c => c.Id == PersonalizacaoModulo.IdAbrir);

                comando.Atalho.Should().Be("Ctrl+,");
                comando.ExecutarAsync().IsCompletedSuccessfully.Should().BeTrue("abrir a janela é síncrono");

                janelas.Abertas.Should().Equal((Modulos.Configuracoes.JanelaDeConfiguracoes.Id, Modulos.Configuracoes.JanelaDeConfiguracoes.SecaoAparencia));
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    sealed class AplicadorQueNaoFazNada : IAplicadorDeTema
    {
        public void Aplicar(DefinicaoDeTema tema, bool animar)
        {
        }
    }
}
