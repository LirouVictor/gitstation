using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Operacoes.Reset;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.OperacoesLote;

public sealed class AcoesDeReset(
    AcoesGit acoes, ResetEmProjeto reset, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos,
    ControlarOperacaoEmAndamento emAndamento)
{
    public Task AbrirAsync(Projeto projeto, string? commit = null) => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento || !await LiberarOperacaoPendenteAsync(projeto)) return;
        var campos = new List<CampoDeFormulario>
        {
            new CampoOpcoes("modo", "Modo do reset", ["Soft", "Mixed", "Hard"], "Soft"),
            new CampoInformacao("efeitos", "Efeitos", [
                "Soft: mantém a staging e os arquivos.",
                "Mixed: redefine a staging e mantém os arquivos.",
                "Hard: descarta alterações locais rastreadas.",
            ]),
        };
        if (commit is null) campos.Insert(0, new CampoTexto("destino", "Commit, branch ou tag de destino", Obrigatorio: true));
        else campos.Insert(0, new CampoInformacao("commit", "Commit de destino", [commit]));

        var pedido = new PedidoDeFormulario("Reset para um commit", projeto.Nome, campos, "Ver prévia");
        var resposta = await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) as RespostaDeFormulario;
        if (resposta is null || !Enum.TryParse<ModoDeReset>(resposta.Texto("modo"), out var modo)) return;

        var plano = await reset.PrepararAsync(projeto, commit ?? resposta.Texto("destino"), modo);
        if (!plano.EhOk) await dialogos.MostrarErroAsync(plano.Erro);
        else await acoes.Rodar(reset, plano.Valor);
    });

    // O reset recusa com merge/rebase/cherry-pick pela metade. Antes ele só falhava no fim; agora oferece abortar primeiro.
    async Task<bool> LiberarOperacaoPendenteAsync(Projeto projeto)
    {
        var tipo = OperacoesEmAndamento.Tipo(OperacaoEmAndamento.Detectar(projeto.Caminho));
        if (tipo == TipoEmAndamento.Nenhuma) return true;
        var nome = OperacoesEmAndamento.Nome(tipo).ToLowerInvariant();
        var abortar = await dialogos.ConfirmarAsync(new Previa($"{projeto.Nome}: {nome} em andamento",
            $"O reset não roda com um {nome} pela metade. Abortar o {nome} agora (a branch volta ao estado de antes dele) e seguir para o reset?",
            [projeto.Nome]));
        if (!abortar) return false;
        await acoes.Rodar(emAndamento, new PedidoDeControle(projeto, PassoDaOperacao.Abortar, JaConfirmado: true));
        return OperacaoEmAndamento.Detectar(projeto.Caminho).Length == 0;
    }
}
