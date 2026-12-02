using System.Windows.Automation;
using GitStation.App.Modulos.Personalizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    void LigarDicasDeAtalho(ServicoDeAtalhos atalhos)
    {
        const string buscarProjeto = "Buscar projeto";
        var rotuloDaBusca = buscarProjeto;
        void Atualizar()
        {
            var mapa = atalhos.Mapa;
            string Dica(string texto, string comando) => mapa.Efetivo(comando) is { } gesto ? $"{texto} ({gesto})" : texto;

            CampoDeComandos.Content = Dica("Buscar comando ou ação…", "paleta.abrir");
            AutomationProperties.SetAcceleratorKey(CampoDeComandos, mapa.Efetivo("paleta.abrir") ?? "");
            rotuloDaBusca = Dica(buscarProjeto, "janela.buscar-projetos");
            CampoDeBusca.ToolTip = rotuloDaBusca;
            AutomationProperties.SetAcceleratorKey(CampoDeBusca, mapa.Efetivo("janela.buscar-projetos") ?? "");
            AtualizarRotuloDaBusca();
            BotaoBarra.ToolTip = Dica("Recolher ou expandir a barra lateral", "janela.barra-lateral");
            LogoDoTrilho.ToolTip = Dica("Expandir a barra lateral", "janela.barra-lateral");
            BotaoAtualizarStatus.ToolTip = Dica("Ler a situação de novo", "janela.atualizar");
        }

        void AtualizarRotuloDaBusca() => CampoDeBusca.PlaceholderText = Cabecalho.EmUmaLinha ? buscarProjeto : rotuloDaBusca;

        Cabecalho.MudouUmaLinha += AtualizarRotuloDaBusca;
        Loaded += (_, _) => Atualizar();
        void AoMudar(Core.Personalizacao.PreferenciasDeAparencia _) => Dispatcher.Invoke(Atualizar);
        atalhos.PreferenciasAlteradas += AoMudar;
        Closed += (_, _) => atalhos.PreferenciasAlteradas -= AoMudar;
    }
}
