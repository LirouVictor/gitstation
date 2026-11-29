using System.Windows.Automation;
using GitStation.App.Modulos.Personalizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    void LigarDicasDeAtalho(ServicoDeAtalhos atalhos)
    {
        void Atualizar()
        {
            var mapa = atalhos.Mapa;
            string Dica(string texto, string comando) => mapa.Efetivo(comando) is { } gesto ? $"{texto} ({gesto})" : texto;

            CampoDeComandos.Content = Dica("Buscar comando ou ação…", "paleta.abrir");
            AutomationProperties.SetAcceleratorKey(CampoDeComandos, mapa.Efetivo("paleta.abrir") ?? "");
            CampoDeBusca.PlaceholderText = Dica("Buscar projeto", "janela.buscar-projetos");
            BotaoBarra.ToolTip = Dica("Recolher ou expandir a barra lateral", "janela.barra-lateral");
            LogoDoTrilho.ToolTip = Dica("Expandir a barra lateral", "janela.barra-lateral");
            BotaoAtualizarStatus.ToolTip = Dica("Ler a situação de novo", "janela.atualizar");
        }

        Loaded += (_, _) => Atualizar();
        void AoMudar(Core.Personalizacao.PreferenciasDeAparencia _) => Dispatcher.Invoke(Atualizar);
        atalhos.PreferenciasAlteradas += AoMudar;
        Closed += (_, _) => atalhos.PreferenciasAlteradas -= AoMudar;
    }
}
