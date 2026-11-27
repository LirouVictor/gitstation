using GitStation.App.Controles;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Comandos;
using GitStation.Core.Configuracoes;
using GitStation.Core.Interacao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GitStation.App.Modulos.Configuracoes;

/// <summary>Comandos de Configurações e Perfis: a paleta Ctrl+K e o menu da barra lateral abrem as mesmas janelas.</summary>
public sealed class ConfiguracoesModulo(IServicoDeJanelas janelas) : IModulo
{
    public string Nome => "Configurações e perfis";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        catalogo.Adicionar(new Comando("config.abrir", "Configurações", Abrir(JanelaDeConfiguracoes.Id), "Configurações", "Settings"));
    }

    Func<CancellationToken, Task> Abrir(string id, object? parametro = null) => _ =>
    {
        janelas.Abrir(id, parametro);
        return Task.CompletedTask;
    };
}

public static class ComposicaoDeConfiguracoes
{
    /// <summary>Liga as telas de Configurações e Perfis; o motor (serviços e cofre) vem do Core.</summary>
    public static IServiceCollection AddConfiguracoesApp(this IServiceCollection servicos)
    {
        servicos.AddConfiguracoes();
        servicos.AddModulo<ConfiguracoesModulo>();
        servicos.AddTransient<ConfiguracoesViewModel>();
        servicos.AddTransient<PainelDeGrupos>();
        servicos.AddSingleton<TransferenciaDeConfiguracoes>();
        servicos.AddTransient<PainelTransferencia>();
        servicos.AddJanela<JanelaDeConfiguracoes>(JanelaDeConfiguracoes.Id);
        return servicos;
    }
}

public static class ConfiguracoesCoreExtensions
{
    /// <summary>Serviços do Core: configurações gerais, cofre com DPAPI e migração do Git Manager antigo.</summary>
    public static IServiceCollection AddConfiguracoes(this IServiceCollection servicos)
    {
        servicos.TryAddSingleton(sp => new ServicoDeConfiguracoes(sp.GetRequiredService<PastaDeDados>()));
        servicos.TryAddSingleton<IProtetorDeSegredos, ProtetorDpapi>();
        servicos.TryAddSingleton(sp => new CofreDeCredenciais(sp.GetRequiredService<PastaDeDados>(), sp.GetRequiredService<IProtetorDeSegredos>()));
        return servicos;
    }
}
