using System.Text;

namespace GitStation.Core.Diff;

public enum AcaoTrecho { Adicionar, Retirar, Descartar }

public sealed partial class ServicoDiff
{
    public async Task<Resultado<Nada>> AplicarTrechoAsync(string repo, ArquivoAlterado arquivo, ModeloDiff previa,
        AcaoTrecho acao, IReadOnlySet<int> esquerda, IReadOnlySet<int> direita, CancellationToken cancelar = default)
    {
        var escopo = acao == AcaoTrecho.Retirar ? EscopoDoDiff.Staging : EscopoDoDiff.AreaDeTrabalho;
        var lista = await ListarEstadoAsync(repo, nome => nome == arquivo.Caminho, cancelar);
        if (!lista.EhOk) return Resultado.Falha<Nada>(lista.Erro);
        var noEscopo = escopo == EscopoDoDiff.Staging ? arquivo.EstaEmStaging : arquivo.CodigoStatus is [_, not ' '];
        if (!noEscopo || arquivo.Tipo != TipoAlteracao.Modificado || !lista.Valor.Contains(arquivo))
            return Resultado.Falha<Nada>(Mensagens.Ler("DiffArquivoMudou"));
        if (acao == AcaoTrecho.Descartar && (await new ConsultasGit(git).OperacaoEmAndamentoAsync(repo, cancelar)).Length > 0)
            return Resultado.Falha<Nada>(Mensagens.Ler("DiffConcluaOperacao"));
        var comando = Git.Em(repo).Opcao("--literal-pathspecs").Comando("diff").Opcao("--no-ext-diff").Opcao("--no-textconv")
            .Opcao("--no-color").Opcao("--src-prefix=a/").Opcao("--dst-prefix=b/").Opcao("--unified=99999999");
        if (acao == AcaoTrecho.Retirar) comando = comando.Opcao("--cached");
        bool inverter = acao != AcaoTrecho.Adicionar;
        if (inverter) comando = comando.Opcao("-R");
        var diff = await git.ExecutarAsync(comando.Caminhos([arquivo.Caminho]), cancelar);
        if (!diff.EhOk) return Resultado.Falha<Nada>(diff.Erro);
        var atual = await MontarLocalAsync(repo, arquivo, escopo, cancelar);
        if (!atual.EhOk) return Resultado.Falha<Nada>(atual.Erro);
        if (string.IsNullOrEmpty(previa.ReferenciaLocal) || previa.ReferenciaLocal != atual.Valor.ReferenciaLocal)
            return Resultado.Falha<Nada>(Mensagens.Ler("DiffHeadMudou"));
        if (!Igual(previa.Esquerda, atual.Valor.Esquerda) || !Igual(previa.Direita, atual.Valor.Direita))
            return Resultado.Falha<Nada>(Mensagens.Ler("DiffConteudoMudou"));
        var patch = FiltrarPatch(diff.Valor.Saida, previa, inverter, inverter ? direita : esquerda, inverter ? esquerda : direita);
        if (patch is null) return Resultado.Falha<Nada>(Mensagens.Ler("DiffTrechoSemAlteracoes"));
        var aplicar = Git.Em(repo).Comando("apply").Opcao("--whitespace=nowarn");
        if (acao != AcaoTrecho.Descartar) aplicar = aplicar.Opcao("--cached");
        var resultado = await git.ExecutarAsync(aplicar.ComEntrada(patch), cancelar);
        return resultado.EhOk ? Resultado.Ok() : Resultado.Falha<Nada>(resultado.Erro);
    }

    static bool Igual(ArquivoTexto? a, ArquivoTexto? b) => a is null || b is null ? a == b :
        a.Codificacao.CodePage == b.Codificacao.CodePage && a.TemBom == b.TemBom && a.Fins.SequenceEqual(b.Fins) && a.Linhas.SequenceEqual(b.Linhas);

    // Latin1 conserva cada byte do patch, inclusive nomes citados pelo Git e arquivos Windows-1252.
    static byte[]? FiltrarPatch(byte[] bytes, ModeloDiff previa, bool inverter, IReadOnlySet<int> remover, IReadOnlySet<int> adicionar)
    {
        var linhas = Encoding.Latin1.GetString(bytes).Split('\n');
        var h = Array.FindIndex(linhas, l => l.StartsWith("@@ ", StringComparison.Ordinal));
        if (h < 2 || !linhas[h - 2].StartsWith("--- ", StringComparison.Ordinal) || !linhas[h - 1].StartsWith("+++ ", StringComparison.Ordinal)) return null;
        List<string> origem = [], destino = [];
        for (var i = h + 1; i < linhas.Length; i++)
        {
            var linha = linhas[i];
            if (linha.Length == 0) continue;
            if (linha[0] is not (' ' or '-' or '+')) return null;
            var texto = linha[1..] + "\n";
            if (i + 1 < linhas.Length && linhas[i + 1].StartsWith('\\')) texto += linhas[++i] + "\n";
            if (linha[0] != '+') origem.Add(texto);
            if (linha[0] != '-') destino.Add(texto);
        }
        if (origem.Count != (inverter ? previa.Dir.Count : previa.Esq.Count) ||
            destino.Count != (inverter ? previa.Esq.Count : previa.Dir.Count)) return null;

        var corpo = new StringBuilder();
        var saldo = 0;
        bool mudou = false;
        foreach (var s in previa.Segmentos)
        {
            var (o, n, d, m) = inverter ? (s.DIni, s.DLen, s.EIni, s.ELen) : (s.EIni, s.ELen, s.DIni, s.DLen);
            for (var k = 0; k < Math.Max(n, m); k++)
            {
                bool tirar = k < n && remover.Contains(o + k + 1);
                bool incluir = k < m && adicionar.Contains(d + k + 1);
                if (k < n) corpo.Append(tirar ? '-' : ' ').Append(origem[o + k]);
                if (incluir) corpo.Append('+').Append(destino[d + k]);
                saldo += (incluir ? 1 : 0) - (tirar ? 1 : 0);
                mudou |= tirar || incluir;
            }
        }
        var depois = origem.Count + saldo;
        return mudou ? Encoding.Latin1.GetBytes($"{linhas[h - 2]}\n{linhas[h - 1]}\n@@ -{(origem.Count == 0 ? 0 : 1)},{origem.Count} +{(depois == 0 ? 0 : 1)},{depois} @@\n{corpo}") : null;
    }
}
