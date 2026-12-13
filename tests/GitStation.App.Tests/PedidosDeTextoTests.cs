using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Tests;

public sealed class PedidosDeTextoTests
{
    [Fact]
    public async Task Queda_encerra_todos_os_pedidos_sobrepostos()
    {
        var pedidos = new PedidosDeTexto();
        var (_, primeiro) = pedidos.Novo();
        var (_, segundo) = pedidos.Novo();

        pedidos.Falhar();

        await FluentActions.Awaiting(() => primeiro).Should().ThrowAsync<EditorParouException>();
        await FluentActions.Awaiting(() => segundo).Should().ThrowAsync<EditorParouException>();
        pedidos.Pendentes.Should().Be(0);
    }

    [Fact]
    public async Task Pedido_sem_resposta_no_prazo_termina_como_editor_sem_resposta()
    {
        var pedidos = new PedidosDeTexto(TimeSpan.FromMilliseconds(100));
        var (_, texto) = pedidos.Novo();

        var erro = await FluentActions.Awaiting(() => texto).Should().ThrowAsync<EditorParouException>();
        erro.Which.SemResposta.Should().BeTrue();
        pedidos.Pendentes.Should().Be(0);
    }

    [Fact]
    public async Task Cada_resposta_vai_para_o_seu_pedido()
    {
        var pedidos = new PedidosDeTexto();
        var (n1, primeiro) = pedidos.Novo();
        var (n2, segundo) = pedidos.Novo();

        pedidos.Responder(n2, "dois");
        pedidos.Responder(n1, "um");
        pedidos.Responder(n1, "repetida");

        (await primeiro).Should().Be("um");
        (await segundo).Should().Be("dois");
        pedidos.Pendentes.Should().Be(0);
    }
}