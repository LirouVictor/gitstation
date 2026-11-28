using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.Diff.Texto;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using ICSharpCode.AvalonEdit;

namespace GitStation.App.Tests;

/// <summary>A prévia de arquivo do Explorador segue o tema e a fonte do editor escolhidos na Personalização, ao vivo.</summary>
public sealed class ExploradorNoTemaDoEditorTests
{
    [Fact]
    public void Previa_usa_cores_fonte_e_tamanho_do_editor_e_acompanha_a_troca()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-explorador-");
        try
        {
            WpfDeTeste.Executar(() =>
            {
                var dados = new PastaDeDados(pasta.FullName);
                var preferencias = new ServicoDePreferencias(new Armazenamento<PreferenciasDeAparencia>(dados, "aparencia", padrao: () => new PreferenciasDeAparencia()));
                var mensageiro = new WeakReferenceMessenger();
                var tema = new ServicoDeTema(new CatalogoDeTemas(), new Armazenamento<PreferenciasDeTema>(dados, "tema", padrao: () => new PreferenciasDeTema("escuro")),
                    new AplicadorQueNaoFazNada(), mensageiro);
                tema.Iniciar();
                preferencias.Alterar(p => p with { TemaDoEditor = "dracula", FamiliaDoEditor = "Consolas", TamanhoDoEditor = 16 });
                var servico = new ServicoDoTemaDoEditor(preferencias, tema, mensageiro);
                var editor = new TextEditor();
                var moldura = new Border { Child = editor };

                var previa = new PreviaNoTemaDoEditor(editor, moldura, servico);
                var trocas = 0;
                previa.Mudou += () => trocas++;

                Cor(moldura.Background).Should().Be(Ler("#282A36"));
                Cor(editor.Foreground).Should().Be(Ler("#F8F8F2"));
                editor.FontSize.Should().Be(16);
                editor.FontFamily.Source.Should().StartWith("Consolas");
                previa.Sintaxe.PalavraChave.Should().Be("#FF79C6");

                preferencias.Alterar(p => p with { TemaDoEditor = "github-claro", TamanhoDoEditor = 12 });

                trocas.Should().Be(1);
                Cor(moldura.Background).Should().Be(Ler("#FFFFFF"));
                editor.FontSize.Should().Be(12);

                previa.Desligar();
                preferencias.Alterar(p => p with { TamanhoDoEditor = 20 });
                editor.FontSize.Should().Be(12, "a janela fechada não escuta mais");
            });
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }

    [Fact]
    public void Realce_pinta_cada_papel_na_cor_do_tema_do_editor()
    {
        var s = TemasDoEditor.Buscar("monokai").Paleta(new CatalogoDeTemas().BuscarOuPadrao(CatalogoDeTemas.IdEscuro)).Sintaxe;

        PaletaDeSintaxe.Cor(PapelDeSintaxe.PalavraChave, s).Should().Be(Ler(s.PalavraChave));
        PaletaDeSintaxe.Cor(PapelDeSintaxe.Comentario, s).Should().Be(Ler(s.Comentario));
        PaletaDeSintaxe.Cor(PapelDeSintaxe.Texto, s).Should().Be(Ler(s.Texto));
        PaletaDeSintaxe.Cor(PapelDeSintaxe.Tipo, s).Should().Be(Ler(s.Tipo));
        PaletaDeSintaxe.Cor(PapelDeSintaxe.Metodo, s).Should().Be(Ler(s.Funcao ?? s.Anotacao));
        PaletaDeSintaxe.EmItalico(PapelDeSintaxe.Comentario).Should().BeTrue();
        PaletaDeSintaxe.EmItalico(PapelDeSintaxe.PalavraChave).Should().BeFalse("o Monaco não põe palavra-chave em negrito nem itálico");
    }

    static Color Cor(Brush pincel) => ((SolidColorBrush)pincel).Color;

    static Color Ler(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    sealed class AplicadorQueNaoFazNada : IAplicadorDeTema
    {
        public void Aplicar(DefinicaoDeTema tema, bool animar)
        {
        }
    }
}
