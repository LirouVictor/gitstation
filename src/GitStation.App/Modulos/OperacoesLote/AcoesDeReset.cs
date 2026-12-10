using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Operacoes.Reset;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.OperacoesLote;

public sealed class AcoesDeReset(
    AcoesGit acoes, ResetEmProjeto reset, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos,
    ControlarOperacaoEmAndamento emAndamento)
{
    public event Action<Projeto>? Concluido;

    public Task AbrirAsync(Projeto projeto, string? commit = null) => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento || !await LiberarOperacaoPendenteAsync(projeto)) return;
        var campos = new List<CampoDeFormulario>
        {
            new CampoOpcoes("modo", Textos.Ler("ResetModo"), ["Soft", "Mixed", "Hard"], "Soft"),
            new CampoInformacao("efeitos", Textos.Ler("ResetEfeitos"), [
                Textos.Ler("ResetSoftEfeito"),
                Textos.Ler("ResetMixedEfeito"),
                Textos.Ler("ResetHardEfeito"),
            ]),
        };
        if (commit is null) campos.Insert(0, new CampoTexto("destino", Textos.Ler("ResetDestino"), Obrigatorio: true));
        else campos.Insert(0, new CampoInformacao("commit", Textos.Ler("ResetCommitDestino"), [commit]));

        var pedido = new PedidoDeFormulario(Textos.Ler("ResetTitulo"), projeto.Nome, campos, Textos.Ler("VerPrevia"));
        var resposta = await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) as RespostaDeFormulario;
        if (resposta is null || !Enum.TryParse<ModoDeReset>(resposta.Texto("modo"), out var modo)) return;

        var plano = await reset.PrepararAsync(projeto, commit ?? resposta.Texto("destino"), modo);
        if (!plano.EhOk)
        {
            await dialogos.MostrarErroAsync(plano.Erro);
            return;
        }

        await acoes.Rodar(reset, plano.Valor, resumo =>
        {
            if (resumo.Oks > 0) Concluido?.Invoke(projeto);
        });
    });

    // O reset recusa com merge/rebase/cherry-pick pela metade. Antes ele só falhava no fim; agora oferece abortar primeiro.
    async Task<bool> LiberarOperacaoPendenteAsync(Projeto projeto)
    {
        var tipo = OperacoesEmAndamento.Tipo(OperacaoEmAndamento.Detectar(projeto.Caminho));
        if (tipo == TipoEmAndamento.Nenhuma) return true;
        var nome = OperacoesEmAndamento.Nome(tipo).ToLowerInvariant();
        var abortar = await dialogos.ConfirmarAsync(new Previa(Textos.Formatar("ResetEmAndamento", projeto.Nome, nome),
            Textos.Formatar("ResetAbortarAntes", nome),
            [projeto.Nome]) { Destrutiva = true });
        if (!abortar) return false;
        await acoes.Rodar(emAndamento, new PedidoDeControle(projeto, PassoDaOperacao.Abortar, JaConfirmado: true));
        return OperacaoEmAndamento.Detectar(projeto.Caminho).Length == 0;
    }
}
