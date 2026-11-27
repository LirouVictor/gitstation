using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Reset;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.OperacoesLote;

public sealed class AcoesDeReset(
    AcoesGit acoes, ResetEmProjeto reset, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos)
{
    public Task AbrirAsync(Projeto projeto, string? commit = null) => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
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
}
