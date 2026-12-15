using System.Windows.Automation;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    void LigarDicasDeAtalho(ServicoDeAtalhos atalhos)
    {
        void Atualizar()
        {
            var mapa = atalhos.Mapa;
            string Dica(string texto, string comando) => mapa.Efetivo(comando) is { } gesto ? $"{texto} ({gesto})" : texto;

            BotaoBarra.ToolTip = Dica(Textos.Ler("AtalhoRecolherBarra"), "janela.barra-lateral");
            LogoDoTrilho.ToolTip = Dica(Textos.Ler("AtalhoExpandirBarra"), "janela.barra-lateral");
            AtualizarNaBuscaUnica.ToolTip = Dica(Textos.Ler("AtualizarStatus"), "janela.atualizar");
            BuscaUnica.PlaceholderText = Dica(Textos.Ler("AtalhoBuscarProjetoOuComando"), "paleta.abrir");
            AutomationProperties.SetName(BuscaUnica, Textos.Ler("AtalhoBuscarProjetoOuComando"));
            AutomationProperties.SetAcceleratorKey(BuscaUnica, mapa.Efetivo("paleta.abrir") ?? "");
        }

        Loaded += (_, _) => Atualizar();
        void AoMudar(Core.Personalizacao.PreferenciasDeAparencia _) => Dispatcher.Invoke(Atualizar);
        atalhos.PreferenciasAlteradas += AoMudar;
        Closed += (_, _) => atalhos.PreferenciasAlteradas -= AoMudar;
    }
}
