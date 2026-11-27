using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Modulos.Diff.Texto;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    void LigarHistorico(PainelTexto lado)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Copiar", Command = ApplicationCommands.Copy, CommandTarget = lado.Editor.TextArea });
        var autoria = new MenuItem { Header = "Autoria da linha" };
        var historico = new MenuItem { Header = "Histórico da linha" };
        menu.Items.Add(autoria);
        menu.Items.Add(historico);
        lado.Editor.ContextMenu = menu;
        int numero = 0;
        lado.Editor.ContextMenuOpening += (_, e) =>
        {
            var linha = e.CursorLeft < 0 ? lado.Editor.TextArea.Caret.Line :
                lado.Editor.GetPositionFromPoint(Mouse.GetPosition(lado.Editor))?.Line ?? 0;
            numero = lado.Linhas.Em(linha)?.Numero ?? 0;
            autoria.IsEnabled = historico.IsEnabled = numero > 0;
        };
        autoria.Click += async (_, _) => await Consultar(false);
        historico.Click += async (_, _) => await Consultar(true);

        async Task Consultar(bool anteriores)
        {
            var direito = lado == Direito;
            var fonte = direito ? _modelo?.Direita : _modelo?.Esquerda;
            if (_arquivo is null || fonte is null || _servico is null) return;
            var nome = direito ? _arquivo.Caminho : _arquivo.Antigo ?? _arquivo.Caminho;
            var revisao = _revisoes is null ? (!direito && _escopoLocal != Core.Diff.EscopoDoDiff.AreaDeTrabalho ? "HEAD" : null)
                : direito ? _revisoes.Depois : _revisoes.Antes ?? _revisoes.Depois + "^1";
            var resultado = await _servico.ConsultarLinhaAsync(_repo, nome, numero, revisao, fonte, anteriores);
            var dialogos = new DialogosDiff(Window.GetWindow(this));
            if (resultado.EhOk) await dialogos.InformarAsync($"{nome} · linha {numero}", resultado.Valor);
            else await dialogos.MostrarErroAsync(resultado.Erro);
        }
    }
}
