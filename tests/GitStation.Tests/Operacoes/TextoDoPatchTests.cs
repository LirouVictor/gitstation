using System.Text;
using GitStation.Core.Operacoes.Patch;

namespace GitStation.Tests.Operacoes;

public sealed class TextoDoPatchTests
{
    const string Mbox = """
        From 1ac608c867b974f753d9ce5af72f392b9393807c Mon Sep 17 00:00:00 2001
        From: =?UTF-8?q?Jo=C3=A3o?= Silva <joao@exemplo.com>
        Date: Tue, 14 Nov 2023 22:15:00 +0000
        Subject: [PATCH 1/2] =?UTF-8?q?Corrige=20a=20vers=C3=A3o?= do
         arquivo

        ---
         a.txt | 2 +-
         1 file changed, 1 insertion(+), 1 deletion(-)

        diff --git a/a.txt b/a.txt
        index 01f84f8..4b127b9 100644
        --- a/a.txt
        +++ b/a.txt
        @@ -1,2 +1,2 @@
         l1
        -l2
        +l2 mud
        --ASSINATURA
        2.53.0

        From 2bc608c867b974f753d9ce5af72f392b9393807c Mon Sep 17 00:00:00 2001
        From: Outra <o@exemplo.com>
        Subject: [PATCH 2/2] Novo arquivo

        diff --git a/b.txt b/b.txt
        new file mode 100644
        index 0000000..ae3b9e5
        --- /dev/null
        +++ b/b.txt
        @@ -0,0 +1 @@
        +x
        """;

    static byte[] Bytes(string texto) => Encoding.UTF8.GetBytes(texto.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("--ASSINATURA", "-- ", StringComparison.Ordinal));

    [Theory]
    [InlineData("diff --git a/x b/x\n", true)]
    [InlineData("  \n\ndiff --git a/x b/x\n", true)]
    [InlineData("From 1ac608c867b974f753d9ce5af72f392b9393807c Mon Sep 17 00:00:00 2001\n", true)]
    [InlineData("From: alguém\n", false)]
    [InlineData("--- a/x\n+++ b/x\n", false)]
    [InlineData("", false)]
    public void Reconhece_patch_pelo_inicio(string texto, bool esperado) => TextoDoPatch.PareceUmPatch(texto).Should().Be(esperado);

    [Fact]
    public void Le_autor_e_assunto_do_format_patch_com_acento_e_linha_dobrada()
    {
        var commit = TextoDoPatch.LerCommit(Bytes(Mbox));

        commit.Should().Be(new CommitDoPatch("João Silva <joao@exemplo.com>", "Corrige a versão do arquivo", 2));
        TextoDoPatch.LerCommit(Bytes("diff --git a/x b/x\n")).Should().BeNull();
    }

    [Fact]
    public void Separa_um_trecho_por_arquivo_sem_assinatura_nem_cabecalho_do_proximo()
    {
        var secoes = TextoDoPatch.Secoes(Bytes(Mbox)).Select(s => Encoding.UTF8.GetString(s)).ToList();

        secoes.Should().HaveCount(2);
        secoes[0].Should().StartWith("diff --git a/a.txt").And.EndWith("+l2 mud\n").And.NotContain("2.53.0");
        secoes[1].Should().StartWith("diff --git a/b.txt").And.NotContain("From ");
        TextoDoPatch.Tipo(Encoding.UTF8.GetBytes(secoes[1])).Should().Be((true, false, false));
    }

    [Fact]
    public void Le_numstat_com_renome_e_binario()
    {
        var saida = "1\t2\ta.txt\0-\t-\timagem.png\0" + "3\t0\t\0velho.txt\0novo.txt\0";

        TextoDoPatch.LerNumstat(saida).Should().Equal(
            ("a.txt", null, 1, 2), ("imagem.png", null, null, null), ("novo.txt", "velho.txt", 3, 0));
    }

    [Fact]
    public void Le_recusas_e_conflitos_do_git_apply()
    {
        const string check = "error: patch failed: a.txt:1\nerror: a.txt: patch does not apply\nerror: c.txt: already exists in working directory\n";
        const string tresVias = "Applied patch to 'a.txt' with conflicts.\nApplied patch to 'b.txt' cleanly.\n";

        TextoDoPatch.Recusados(check, ["a.txt", "b.txt", "c.txt"]).Should().BeEquivalentTo(["a.txt", "c.txt"]);
        TextoDoPatch.ComConflito(tresVias).Should().BeEquivalentTo(["a.txt"]);
        TextoDoPatch.EmTresVias(tresVias).Should().BeEquivalentTo(["b.txt"]);
    }

    [Fact]
    public void Texto_copiado_com_cabecalho_em_crlf_volta_ao_lf_e_conteudo_crlf_continua_crlf()
    {
        // O que tinha LF virou CRLF; o que já era CRLF (conteúdo de arquivo Windows) virou CR CR LF.
        var copiado = "diff --git a/x b/x\r\n--- a/x\r\n+++ b/x\r\n@@ -1 +1 @@\r\n-a\r\r\n+b\r\r\n";

        Encoding.UTF8.GetString(TextoDoPatch.DoTextoCopiado(copiado)).Should().Be("diff --git a/x b/x\n--- a/x\n+++ b/x\n@@ -1 +1 @@\n-a\r\n+b\r\n");
        Encoding.UTF8.GetString(TextoDoPatch.DoTextoCopiado("diff --git a/x b/x\n+b\r\n")).Should().Be("diff --git a/x b/x\n+b\r\n");
    }
}
