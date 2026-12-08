using System.Windows.Automation;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    void LigarDicasDeAtalho(ServicoDeAtalhos atalhos)
    {
        var buscarProjeto = Textos.Ler("AtalhoBuscarProjeto");
        var rotuloDaBusca = buscarProjeto;
        void Atualizar()
        {
            var mapa = atalhos.Mapa;
            string Dica(string texto, string comando) => mapa.Efetivo(comando) is { } gesto ? $"{texto} ({gesto})" : texto;

            CampoDeComandos.Content = Dica(Textos.Ler("AtalhoBuscarComando"), "paleta.abrir");
            AutomationProperties.SetAcceleratorKey(CampoDeComandos, mapa.Efetivo("paleta.abrir") ?? "");
            rotuloDaBusca = Dica(buscarProjeto, "janela.buscar-projetos");
            CampoDeBusca.ToolTip = rotuloDaBusca;
            AutomationProperties.SetAcceleratorKey(CampoDeBusca, mapa.Efetivo("janela.buscar-projetos") ?? "");
            AtualizarRotuloDaBusca();
            BotaoBarra.ToolTip = Dica(Textos.Ler("AtalhoRecolherBarra"), "janela.barra-lateral");
            LogoDoTrilho.ToolTip = Dica(Textos.Ler("AtalhoExpandirBarra"), "janela.barra-lateral");
            BotaoAtualizarStatus.ToolTip = Dica(Textos.Ler("AtalhoLerDeNovo"), "janela.atualizar");
            AtualizarNaBuscaUnica.ToolTip = Dica(Textos.Ler("AtualizarStatus"), "janela.atualizar");
            BuscaUnica.PlaceholderText = Dica(Textos.Ler("AtalhoBuscarProjetoOuComando"), "paleta.abrir");
            AutomationProperties.SetName(BuscaUnica, Textos.Ler("AtalhoBuscarProjetoOuComando"));
            AutomationProperties.SetAcceleratorKey(BuscaUnica, mapa.Efetivo("paleta.abrir") ?? "");
        }

        void AtualizarRotuloDaBusca() => CampoDeBusca.PlaceholderText = Cabecalho.EmUmaLinha ? buscarProjeto : rotuloDaBusca;

        Cabecalho.MudouUmaLinha += AtualizarRotuloDaBusca;
        _atualizarDicas = Atualizar;
        Loaded += (_, _) => Atualizar();
        void AoMudar(Core.Personalizacao.PreferenciasDeAparencia _) => Dispatcher.Invoke(Atualizar);
        atalhos.PreferenciasAlteradas += AoMudar;
        Closed += (_, _) => atalhos.PreferenciasAlteradas -= AoMudar;
    }
}
