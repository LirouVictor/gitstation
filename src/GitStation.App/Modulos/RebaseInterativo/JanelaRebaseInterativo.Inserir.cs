using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Operacoes.RebaseInterativo;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>
/// "Inserir commit…": um commit de outra branch ou tag entra no plano como pick, depois da seleção. O git o aplica como um
/// cherry-pick. Sai do plano pelo Delete, sem drop, porque não é da branch.
/// </summary>
public partial class JanelaRebaseInterativo
{
    Task<Resultado<CommitDeFora>> ResolverCommitAsync(string referencia, CancellationToken ct) =>
        _projeto is { } projeto && _editor is { } editor
            ? _preparo.ResolverCommitAsync(projeto.Caminho, editor.Previa.Plano, referencia, ct)
            : Task.FromResult(Core.Resultado.Falha<CommitDeFora>(Core.Localizacao.Mensagens.Formatar("PlanoCommitDesconhecido", referencia)));

    void AoInserirCommit(object sender, RoutedEventArgs e) => InserirCommitAsync().SemEsperar();

    internal async Task InserirCommitAsync()
    {
        if (_editor is not { } editor || _projeto is not { } projeto || NaAbaDeTexto) return;
        var selecionadas = Selecionadas();
        var depois = selecionadas.Count > 0 ? selecionadas[^1] + 1 : editor.Passos.Count;
        var noPlano = editor.Passos.Where(p => p.EhCommit).Select(p => p.Hash).ToHashSet(StringComparer.Ordinal);
        var sugestoes = (await _preparo.CommitsDeForaAsync(projeto.Caminho, editor.Previa.Plano)).Where(c => !noPlano.Contains(c.Hash))
            .ToDictionary(c => $"{c.Curto} · {c.Assunto} · {c.Origem}", StringComparer.Ordinal);
        var resposta = await _janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, new PedidoDeFormulario(Textos.Ler("RebaseInserirCommitTitulo"),
            Textos.Ler("RebaseInserirCommitDescricao"),
            [new CampoEscolha("commit", Textos.Ler("RebaseInserirCommitCampo"), [.. sugestoes.Keys])],
            Textos.Ler("RebaseInserirCommitConfirmar"), Largura: 760, Altura: 300)) as RespostaDeFormulario;
        var escolhido = resposta?.Texto("commit").Trim() ?? "";
        if (escolhido.Length == 0) return;
        var sugestao = sugestoes.GetValueOrDefault(escolhido);
        var resolvido = await ResolverCommitAsync(sugestao?.Hash ?? escolhido, default);
        if (!resolvido.EhOk)
        {
            await _dialogos.MostrarErroAsync(resolvido.Erro);
            return;
        }
        var deFora = sugestao is null ? resolvido.Valor : resolvido.Valor with { Commit = resolvido.Valor.Commit with { Origem = sugestao.Origem } };
        if (!editor.InserirDeFora(depois, deFora))
        {
            await _dialogos.InformarAsync(Textos.Ler("RebaseInserirCommitTitulo"),
                Textos.Formatar("RebaseInserirCommitJaNoPlano", resolvido.Valor.Commit.Curto));
            return;
        }
        AtualizarPlano([depois]);
    }
}
