using System.Text;

namespace GitStation.Core.Diff;

public enum AcaoTrecho { Adicionar, Retirar, Descartar }

public sealed partial class ServicoDiff
{
    public async Task<Resultado<Nada>> AplicarTrechoAsync(string repo, ArquivoAlterado arquivo, ModeloDiff previa,
        AcaoTrecho acao, IReadOnlySet<int> esquerda, IReadOnlySet<int> direita, CancellationToken cancelar = default)
    {
        var escopo = acao == AcaoTrecho.Retirar ? EscopoDoDiff.Staging : EscopoDoDiff.AreaDeTrabalho;
        var lista = await ListarLocaisAsync(repo, escopo, cancelar);
        if (!lista.EhOk) return Resultado.Falha<Nada>(lista.Erro);
        if (arquivo.Tipo != TipoAlteracao.Modificado || !lista.Valor.Contains(arquivo))
            return Resultado.Falha<Nada>("O arquivo mudou. Atualize o diff.");
        if (acao == AcaoTrecho.Descartar && (await new ConsultasGit(git).OperacaoEmAndamentoAsync(repo, cancelar)).Length > 0)
            return Resultado.Falha<Nada>("Conclua a operação Git em andamento antes de descartar.");
        var comando = Git.Em(repo).Opcao("--literal-pathspecs").Comando("diff").Opcao("--no-ext-diff").Opcao("--no-textconv")
            .Opcao("--no-color").Opcao("--src-prefix=a/").Opcao("--dst-prefix=b/").Opcao("--unified=99999999");
        if (acao == AcaoTrecho.Retirar) comando = comando.Opcao("--cached");
        bool inverter = acao != AcaoTrecho.Adicionar;
        if (inverter) comando = comando.Opcao("-R");
        var diff = await git.ExecutarAsync(comando.Caminhos([arquivo.Caminho]), cancelar);
        if (!diff.EhOk) return Resultado.Falha<Nada>(diff.Erro);
        var atual = await MontarLocalAsync(repo, arquivo, escopo, cancelar);
        if (!atual.EhOk) return Resultado.Falha<Nada>(atual.Erro);
        if (!Igual(previa.Esquerda, atual.Valor.Esquerda) || !Igual(previa.Direita, atual.Valor.Direita))
            return Resultado.Falha<Nada>("O conteúdo mudou desde a abertura. Atualize o diff.");
        var patch = FiltrarPatch(diff.Valor.Saida, inverter ? direita : esquerda, inverter ? esquerda : direita);
        if (patch is null) return Resultado.Falha<Nada>("O trecho selecionado não contém alterações aplicáveis.");
        var aplicar = Git.Em(repo).Comando("apply").Opcao("--whitespace=nowarn");
        if (acao != AcaoTrecho.Descartar) aplicar = aplicar.Opcao("--cached");
        var resultado = await git.ExecutarAsync(aplicar.ComEntrada(patch), cancelar);
        return resultado.EhOk ? Resultado.Ok() : Resultado.Falha<Nada>(resultado.Erro);
    }

    static bool Igual(ArquivoTexto? a, ArquivoTexto? b) => a is not null && b is not null &&
        a.Codificacao.CodePage == b.Codificacao.CodePage && a.TemBom == b.TemBom && a.Fins.SequenceEqual(b.Fins) && a.Linhas.SequenceEqual(b.Linhas);

    // Latin1 conserva cada byte do patch, inclusive nomes citados pelo Git e arquivos Windows-1252.
    static byte[]? FiltrarPatch(byte[] bytes, IReadOnlySet<int> remover, IReadOnlySet<int> adicionar)
    {
        var linhas = Encoding.Latin1.GetString(bytes).Split('\n');
        var h = Array.FindIndex(linhas, l => l.StartsWith("@@ ", StringComparison.Ordinal));
        if (h < 2 || !linhas[h - 2].StartsWith("--- ", StringComparison.Ordinal) || !linhas[h - 1].StartsWith("+++ ", StringComparison.Ordinal)) return null;
        var corpo = new StringBuilder();
        int origem = 0, destino = 0, saldo = 0;
        bool mudou = false, incluiu = false;
        foreach (var linha in linhas.Skip(h + 1))
        {
            if (linha.Length == 0) continue;
            var sinal = linha[0];
            if (sinal == '\\')
            {
                if (incluiu) corpo.Append(linha).Append('\n');
                continue;
            }
            if (sinal is not (' ' or '-' or '+')) return null;
            if (sinal != '+') origem++;
            if (sinal != '-') destino++;
            incluiu = sinal != '+' || adicionar.Contains(destino);
            if (!incluiu) continue;
            if (sinal == '-' && !remover.Contains(origem)) sinal = ' ';
            if (sinal != ' ') { mudou = true; saldo += sinal == '+' ? 1 : -1; }
            corpo.Append(sinal).Append(linha.AsSpan(1)).Append('\n');
        }
        var depois = origem + saldo;
        return mudou ? Encoding.Latin1.GetBytes($"{linhas[h - 2]}\n{linhas[h - 1]}\n@@ -{(origem == 0 ? 0 : 1)},{origem} +{(depois == 0 ? 0 : 1)},{depois} @@\n{corpo}") : null;
    }
}
