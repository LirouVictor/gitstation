using System.Windows;

namespace GitStation.App.Icones;

/// <summary>
/// Ícone do app personalizado (por tema) na janela e no botão dela na barra de tarefas; sem ele, o logo do GitStation.
/// Vale para a <see cref="Controles.JanelaBase"/> e para as janelas avulsas do diff e do conflito, que têm botão próprio na barra.
/// Precisa ser um ícone explícito: voltar a Icon = null deixaria a barra de tarefas com o ícone personalizado anterior.
/// </summary>
public static class IconeDaJanela
{
    public static void Ligar(Window janela)
    {
        if (ServicoDeIcones.Compartilhado is not { } servico) return;
        void Aplicar()
        {
            var caminho = servico.Caminho(UsoDoIcone.App, null);
            janela.Icon = (caminho is null ? null : servico.Imagem(caminho)) ?? ServicoDeIcones.IconePadrao();
        }

        servico.Alterado += Aplicar;
        janela.Closed += (_, _) => servico.Alterado -= Aplicar;
        Aplicar();
    }
}
