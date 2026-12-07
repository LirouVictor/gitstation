using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Menus das pílulas. Na barra flutuante, o que não cabe na linha vai para o topo do menu Mais (a barra decide quais em
/// <see cref="BarraDePilulas.Transbordadas"/>), com os mesmos comandos e motivos das pílulas.
/// </summary>
public partial class JanelaPrincipal
{
    // O menu é montado no clique: a pílula Mais lê o Menu logo depois do evento, então já sai com o que transbordou agora.
    void LigarTransbordo(AcaoDaBarra mais, Pilula pilula)
    {
        BarraDePilulas.PilulaDoTransbordo = pilula;
        pilula.Click += (_, _) => pilula.Menu = MenuDoMais(mais);
    }

    System.Windows.Controls.ContextMenu MenuDoMais(AcaoDaBarra mais)
    {
        var menu = CriarMenu(mais.Menu);
        var acoes = _modelo.Acoes.Acoes.ToDictionary(a => a.Definicao.Texto);
        var transbordadas = BarraDePilulas.Transbordadas.OfType<Pilula>()
            .Select(p => acoes.GetValueOrDefault(p.Tag as string ?? "")).OfType<AcaoDaBarra>().ToList();
        if (transbordadas.Count == 0) return menu;

        menu.Items.Insert(0, new Separator());
        for (var i = transbordadas.Count - 1; i >= 0; i--) menu.Items.Insert(0, EntradaDaPilula(transbordadas[i]));
        return menu;
    }

    static Wpf.Ui.Controls.MenuItem EntradaDaPilula(AcaoDaBarra acao)
    {
        var d = acao.Definicao;
        var entrada = new Wpf.Ui.Controls.MenuItem
        {
            Header = d.Rotulo,
            Icon = new SymbolIcon(FabricaDeComandos.Icone(d.Icone)),
            IsEnabled = acao.Habilitada,
            ToolTip = acao.Motivo ?? d.Dica,
        };
        ToolTipService.SetShowOnDisabled(entrada, true);
        if (acao.TemMenu)
        {
            foreach (var item in acao.Menu) entrada.Items.Add(Entrada(item));
        }
        else if (acao.Principal is { } principal)
        {
            entrada.InputGestureText = principal.Atalho ?? string.Empty;
            entrada.Command = new AsyncRelayCommand(() => principal.ExecutarAsync());
        }

        return entrada;
    }

    static System.Windows.Controls.ContextMenu CriarMenu(IReadOnlyList<ItemDeMenu> itens)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        foreach (var item in itens) menu.Items.Add(Entrada(item));
        return menu;
    }

    static Wpf.Ui.Controls.MenuItem Entrada(ItemDeMenu item)
    {
        var comando = item.Comando;
        var entrada = new Wpf.Ui.Controls.MenuItem
        {
            Header = comando.Texto,
            Icon = new SymbolIcon(FabricaDeComandos.Icone(comando.Icone)),
            InputGestureText = comando.Atalho ?? string.Empty,
            IsEnabled = item.Habilitado,
            ToolTip = item.Motivo,
            Command = new AsyncRelayCommand(() => comando.ExecutarAsync()),
        };
        ToolTipService.SetShowOnDisabled(entrada, true);
        return entrada;
    }
}
