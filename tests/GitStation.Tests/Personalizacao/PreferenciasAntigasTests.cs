using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;

namespace GitStation.Tests.Personalizacao;

public sealed class PreferenciasAntigasTests : IDisposable
{
    readonly string _pasta = Path.Combine(Path.GetTempPath(), "gitstation-aparencia-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    [Fact]
    public void Aparencia_salva_com_a_densidade_que_saiu_carrega_sem_erro()
    {
        // A opção "Densidade" (Confortável/Compacta) saiu; o aparencia.json de quem a usou ainda traz o campo.
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(Path.Combine(_pasta, PreferenciasDeAparencia.Nome + ".json"),
            """{ "versao": 1, "dados": { "densidade": "Compacta", "fonte": "Grande", "lateralClara": true } }""");
        var armazenamento = new Armazenamento<PreferenciasDeAparencia>(new PastaDeDados(_pasta), PreferenciasDeAparencia.Nome,
            padrao: () => new PreferenciasDeAparencia());

        var lido = armazenamento.Carregar();

        lido.EhOk.Should().BeTrue();
        lido.Valor.Fonte.Should().Be(TamanhoDeFonte.Grande);
        lido.Valor.LateralClara.Should().BeTrue();
        armazenamento.Salvar(lido.Valor).EhOk.Should().BeTrue();
        File.ReadAllText(armazenamento.Arquivo).Should().NotContainEquivalentOf("densidade", "o campo que saiu some na próxima gravação");
    }
}
