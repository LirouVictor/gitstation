using GitStation.App.Modulos.CherryPick;
using GitStation.App.Tema;

namespace GitStation.App.Tests;

public class DesenhoDoGrafoTests
{
    [Fact]
    public void Colunas_usam_as_cinco_cores_do_logo_em_rodizio()
    {
        Enumerable.Range(0, 5).Select(DesenhoDoGrafo.CorDaColuna).Should().OnlyHaveUniqueItems();
        DesenhoDoGrafo.CorDaColuna(5).Should().Be(DesenhoDoGrafo.CorDaColuna(0));
        DesenhoDoGrafo.CorDaColuna(7).Should().Be(DesenhoDoGrafo.CorDaColuna(2));
    }

    [Fact]
    public void Toda_cor_de_coluna_existe_em_todos_os_temas()
    {
        foreach (var tema in new CatalogoDeTemas().Todos)
        {
            var recursos = DicionarioDoTema.Montar(tema);
            foreach (var chave in DesenhoDoGrafo.CoresDasColunas) recursos.Contains(chave).Should().BeTrue($"{tema.Id}: {chave}");
        }
    }
}
