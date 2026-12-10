using System.Text.Json;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class LeituraDePreviaTests
{
    [Fact]
    public async Task Trocar_e_fechar_cancelam_so_a_leitura_correspondente()
    {
        var previa = new LeituraDePrevia();
        var outraPrevia = new LeituraDePrevia();
        CancellationToken primeiro = default, segundo = default, outro = default;
        Task Esperar(CancellationToken cancelar) => Task.Delay(Timeout.InfiniteTimeSpan, cancelar);

        var primeiraLeitura = previa.LerAsync(t => Esperar(primeiro = t));
        var outraLeitura = outraPrevia.LerAsync(t => Esperar(outro = t));
        var segundaLeitura = previa.LerAsync(t => Esperar(segundo = t));
        try
        {
            await primeiraLeitura.WaitAsync(TimeSpan.FromSeconds(5));
            primeiro.IsCancellationRequested.Should().BeTrue();
            segundo.IsCancellationRequested.Should().BeFalse();
            outro.IsCancellationRequested.Should().BeFalse();

            previa.Cancelar();
            await segundaLeitura.WaitAsync(TimeSpan.FromSeconds(5));
            segundo.IsCancellationRequested.Should().BeTrue();
            outro.IsCancellationRequested.Should().BeFalse();
        }
        finally
        {
            previa.Cancelar();
            outraPrevia.Cancelar();
            await outraLeitura.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public void Mensagem_do_Monaco_preserva_o_texto_e_os_dados_do_editor()
    {
        const string texto = "class Revisão {\r\n    String nome = \"café ☕\";\n}\r\n";
        using var json = JsonDocument.Parse(PonteMonaco.SerializarMensagem("mostrar", new { Antes = texto, Crlf = true }));
        var mensagem = json.RootElement;

        mensagem.GetProperty("tipo").GetString().Should().Be("mostrar");
        var dados = mensagem.GetProperty("dados");
        dados.GetProperty("antes").GetString().Should().Be(texto);
        dados.GetProperty("crlf").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void Mensagem_de_diff_preserva_Unicode_crlf_e_aspas_entre_trechos()
    {
        var texto = new string('a', 8191) + "😀\r\n" + new string('é', 9000) + " \"café\" \\ \t\0\nsem quebra final";
        var mensagem = new { Antes = new TextoMonaco(ArquivoTexto.DeTexto(texto)), Depois = new TextoMonaco(null), Crlf = true };
        var serializado = PonteMonaco.SerializarMensagem("mostrar", mensagem);
        var esperado = PonteMonaco.SerializarMensagem("mostrar", new { Antes = texto, Depois = "", Crlf = true });

        serializado.Should().Be(esperado);
    }
}
