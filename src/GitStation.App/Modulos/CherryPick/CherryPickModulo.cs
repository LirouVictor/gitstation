using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Comandos do módulo: a pílula Cherry-pick (histórico dos marcados) e a fila no menu Mais.</summary>
public sealed class CherryPickModulo(IServicoDeJanelas janelas, IProjetos projetos) : IModulo
{
    public const string IdDoHistorico = "git.cherry-pick";
    public const string IdDaFila = "git.cherry-fila";
    public const string JanelaDeConsulta = "git.historico";
    public const string JanelaDoHistorico = "cherry.historico";

    public string Nome => "Cherry-pick";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        catalogo.Adicionar(new Comando(IdDoHistorico, Textos.Ler("ComandoCherryPickHistoricoDosProjetosMarcados"), _ =>
        {
            janelas.Abrir(JanelaDoHistorico);
            return Task.CompletedTask;
        }, "Git", "ArrowSplit", Habilitado: () => projetos.Marcados.Count > 0));

        catalogo.Adicionar(new Comando("git.historico-marcados", Textos.Ler("ComandoHistoricoDosProjetosMarcados"), _ =>
        {
            janelas.Abrir(JanelaDeConsulta, projetos.Marcados.ToArray());
            return Task.CompletedTask;
        }, "Mais", "History", Habilitado: () => projetos.Marcados.Count > 0));

        catalogo.Adicionar(new Comando(JanelaBuscaDeAlteracoes.Id, Textos.Ler("ComandoBuscarAlteracoesNoHistoricoDosMarcados"), _ =>
        {
            janelas.Abrir(JanelaBuscaDeAlteracoes.Id, projetos.Marcados.ToArray());
            return Task.CompletedTask;
        }, "Mais", "Search", Habilitado: () => projetos.Marcados.Count > 0));

        catalogo.Adicionar(new Comando(IdDaFila, Textos.Ler("InterfaceFilaDeCherryPick"), _ =>
        {
            janelas.Abrir(JanelaCherryPickViewModel.IdDaFila);
            return Task.CompletedTask;
        }, "Mais", "TaskListSquareLtr"));
    }
}

public static class CherryPickExtensoes
{
    /// <summary>Liga o módulo no app: comandos, janelas e o editor de conflito do módulo Diff (usado por "Resolver aqui").</summary>
    public static IServiceCollection AddCherryPickTelas(this IServiceCollection servicos)
    {
        servicos.TryAddSingleton<GitStation.Core.Diff.ServicoConflito>();
        servicos.TryAddSingleton<JanelaConflito.Fabrica>();
        servicos.AddTransient<JanelaCherryPickViewModel>();
        servicos.AddTransient<FilaViewModel>();
        servicos.AddJanela<JanelaCherryPick>(CherryPickModulo.JanelaDoHistorico);
        servicos.AddSingleton(new RegistroDeJanela(CherryPickModulo.JanelaDeConsulta, typeof(JanelaCherryPick)));
        servicos.AddJanela<JanelaFila>(JanelaCherryPickViewModel.IdDaFila);
        servicos.AddSingleton<ExploradorGit>();
        servicos.AddJanela<JanelaExploradorGit>(JanelaExploradorGit.Id);
        servicos.AddSingleton(new RegistroDeJanela(JanelaExploradorGit.IdReflog, typeof(JanelaExploradorGit)));
        servicos.AddJanela<JanelaBlame>(JanelaBlame.Id);
        servicos.AddJanela<JanelaHistoricoDoArquivo>(JanelaHistoricoDoArquivo.Id);
        servicos.AddSingleton(new RegistroDeJanela(JanelaHistoricoDoArquivo.IdDasLinhas, typeof(JanelaHistoricoDoArquivo)));
        servicos.AddSingleton<BuscaDeAlteracoes>();
        servicos.AddJanela<JanelaBuscaDeAlteracoes>(JanelaBuscaDeAlteracoes.Id);
        return servicos.AddModulo<CherryPickModulo>();
    }
}
