using System.Runtime.InteropServices;

namespace GitStation.Tests.Diff;

public sealed class JuncaoSvnTests
{
    [Fact]
    public void Motor_nativo_mapeia_as_ocorrencias_repetidas_pela_posicao_na_base()
    {
        if (!WindowsX64()) return;
        var origem = ArquivoTexto.DeTexto("x\nbase\nx\nbase\nx\n");
        var atual = ArquivoTexto.DeTexto("x\nlado A\nx\nbase\nx\n");
        var entrando = ArquivoTexto.DeTexto("x\nbase\nx\nlado B\nx\n");

        var blocos = LibSvnDiff.Comparar(origem, entrando, atual);

        blocos.Should().NotBeNull("o pacote Windows x64 inclui a libsvn_diff");
        var mudancas = blocos!.Where(b => b.Tipo != TipoTrechoSvn.Igual);
        mudancas.Should().Equal(
            new TrechoSvn(TipoTrechoSvn.Atual, 1, 1, 1, 1, 1, 1),
            new TrechoSvn(TipoTrechoSvn.Entrando, 3, 1, 3, 1, 3, 1));
    }

    [Fact]
    public void Usa_a_posicao_do_marcador_quando_os_mesmos_trechos_aparecem_duas_vezes()
    {
        if (!WindowsX64()) return;
        var origem = ArquivoTexto.DeTexto("inicio A\ntotal\ntitulo\nfim A\ninicio B\ntotal\ntitulo\nfim B\n");
        var atual = ArquivoTexto.DeTexto("inicio A\ntotal\nfim A\ninicio B\ntotal\nfim B\n");
        var entrando = ArquivoTexto.DeTexto("inicio A\nnovo total\ntitulo\nfim A\ninicio B\nnovo total\ntitulo\nfim B\n");
        string[] marcador = ["<<<<<<< HEAD", "total", "=======", "novo total", "titulo", ">>>>>>> commit"];
        var disco = JuncaoConflito.Ler(["inicio A", .. marcador, "fim A", "inicio B", .. marcador, "fim B"]);

        var resultado = JuncaoSvn.Refinar(disco, origem, atual, entrando);

        resultado.Conflitos.Should().BeEmpty();
        resultado.Resultado.Should().Equal("inicio A", "novo total", "fim A", "inicio B", "novo total", "fim B");
    }

    [Fact]
    public void Preserva_edicao_no_disco_e_reduz_um_marcador_a_disputa_real()
    {
        if (!WindowsX64()) return;
        var origem = ArquivoTexto.DeTexto("inicio\ntotal\ntitulo\nbase\nfim\n");
        var atual = ArquivoTexto.DeTexto("inicio\ntotal\nmeu\nfim\n");
        var entrando = ArquivoTexto.DeTexto("inicio\ntotal a direita\ntitulo\noutro\nfim\n");
        var disco = JuncaoConflito.Ler(["inicio editado", "<<<<<<< HEAD", "total", "meu",
            "=======", "total a direita", "titulo", "outro", ">>>>>>> commit", "fim"]);

        var resultado = JuncaoSvn.Refinar(disco, origem, atual, entrando);

        // A deleção de título e a mudança da linha seguinte estão no mesmo trecho do lado atual.
        var conflito = resultado.Conflitos.Should().ContainSingle().Which;
        resultado.Resultado.Should().Equal("inicio editado", "total a direita", JuncaoConflito.TextoDaMarca(1, 1), "fim");
        conflito.Atual.Should().Equal("meu");
        conflito.Entrando.Should().Equal("titulo", "outro");
    }

    static bool WindowsX64() => OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64;
}
