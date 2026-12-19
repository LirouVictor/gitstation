using System.IO;
using System.Windows;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.Diff;
using GitStation.TestKit;

namespace GitStation.App.Tests;

/// <summary>Diff e Conflito são FluentWindow avulsas (não JanelaBase): precisam da faixa do logo e da barra na cor do tema.</summary>
public sealed class JanelasDoDiffNoTemaTests
{
    [Fact]
    public void Diff_e_conflito_tem_a_faixa_do_logo_e_a_barra_no_fundo_do_tema()
    {
        var pasta = Path.GetTempPath();
        WpfDeTeste.Executar(() =>
        {
            // Dentro do Executar: fora dele o Application nasce em outra thread e outro teste o vê antes dos dicionários.
            WpfDeTeste.CarregarRecursosDoApp();
            var tema = Tema.DicionarioDoTema.Montar(new Tema.CatalogoDeTemas().Buscar(Tema.CatalogoDeTemas.IdClaro)!);
            Application.Current.Resources.MergedDictionaries.Add(tema);
            var diff = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar())).Criar(pasta);
            var conflito = new JanelaConflito.Fabrica(new ServicoConflito(GitDeTeste.Criar())).Criar(pasta);
            foreach (var (janela, barra) in new[] { ((Window)diff, diff.Barra), (conflito, conflito.Barra) })
            {
                Logicos(janela).OfType<FaixaDoLogo>().Should().ContainSingle(janela.GetType().Name);
                barra.Background.Should().BeSameAs(Application.Current.FindResource("Tema.Fundo"), janela.GetType().Name);
                Logicos(janela).OfType<AjudaDoDiff>().Should().ContainSingle().Which.DoConflito
                    .Should().Be(janela == conflito);
                janela.Close();
            }

            Application.Current.Resources.MergedDictionaries.Remove(tema);
        });
    }

    static IEnumerable<object> Logicos(object raiz)
    {
        yield return raiz;
        if (raiz is not DependencyObject o) yield break;
        foreach (var filho in LogicalTreeHelper.GetChildren(o))
            foreach (var x in Logicos(filho)) yield return x;
    }
}
