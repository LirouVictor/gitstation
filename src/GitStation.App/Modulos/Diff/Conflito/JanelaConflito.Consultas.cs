using System.IO;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.Diff.Conflito;

public partial class JanelaConflito
{
    /// <summary>
    /// Blame e histórico do arquivo de cada lado abrem nas janelas de sempre. Quem clica está nesta janela (a ativa), que vira a dona:
    /// a janela nova fica por cima dela, e não presa atrás da modal como ficaria com a principal de dona.
    /// </summary>
    internal void LigarConsultas(IServicoDeJanelas janelas)
    {
        Monaco.PediuBlame += consulta => janelas.Abrir(JanelaBlame.Id, Pedido(consulta));
        Monaco.PediuHistorico += consulta => janelas.Abrir(JanelaHistoricoDoArquivo.Id, Pedido(consulta));
    }

    PedidoDeArquivoGit Pedido(ConsultaDoConflito consulta) =>
        new(new Projeto(Path.GetFileName(_repo.TrimEnd('\\', '/')), _repo), consulta.Revisao, consulta.Caminho, Lado: consulta.Lado);
}
