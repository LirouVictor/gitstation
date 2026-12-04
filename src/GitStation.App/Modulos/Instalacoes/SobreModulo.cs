using GitStation.App.Localizacao;
using System.IO;
using GitStation.App.Controles;
using GitStation.Core.Atualizacao;
using GitStation.Core.Comandos;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Interacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Modulos.Instalacoes;

/// <summary>Comando Sobre / Atualizações no menu Mais e na paleta Ctrl+K.</summary>
public sealed class SobreModulo(IServicoDeJanelas janelas) : IModulo
{
    public const string IdDoComando = "app.sobre";

    public string Nome => Textos.Ler("InterfaceSobreAtualizacoes");

    public void Registrar(ICatalogoDeComandos catalogo) =>
        catalogo.Adicionar(new Comando(IdDoComando, Textos.Ler("InterfaceSobreAtualizacoes"), _ =>
        {
            janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id, Configuracoes.JanelaDeConfiguracoes.SecaoAtualizacoes);
            return Task.CompletedTask;
        }, "Mais", "Info"));
}

public static class SobreExtensoes
{
    public static IServiceCollection AddSobreAtualizacoes(this IServiceCollection servicos, bool gitStation = false)
    {
        servicos.AddSingleton<IFabricaDeGerente>(_ => gitStation
            ? new FabricaDeGerenteVelopack(origem => FabricaDeOrigem.Criar(origem, token: null, considerarPreReleases: false))
            : new FabricaDeGerenteVelopack());
        servicos.AddSingleton(sp =>
        {
            var caminho = gitStation
                ? Path.Combine(sp.GetRequiredService<PastaDeDados>().Caminho, "atualizacao.json")
                : OpcoesDeAtualizacao.CaminhoPadrao;
            return new ServicoDeInstalacoes(sp.GetRequiredService<IFabricaDeGerente>(),
                OpcoesDeAtualizacao.Carregar(caminho, usarOrigemDoAmbiente: !gitStation), caminho, VersaoDoApp.Atual, !gitStation);
        });
        servicos.AddTransient<SobreViewModel>();
        servicos.AddJanela<JanelaSobre>(JanelaSobre.Id);
        return servicos.AddModulo<SobreModulo>();
    }
}

public static class VersaoDoApp
{
    public static string Atual => typeof(VersaoDoApp).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";
}
