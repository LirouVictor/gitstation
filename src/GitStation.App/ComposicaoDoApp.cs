using System.IO;
using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Animacoes;
using GitStation.App.Controles;
using GitStation.App.Galeria;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.App.Tema;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.CherryPick;
using GitStation.Core.Comandos;
using GitStation.Core.Estado;
using GitStation.Core.Interacao;
using GitStation.Core.Personalizacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitStation.App;

/// <summary>
/// Como o app foi aberto: normal; <c>--projetos &lt;pasta&gt;</c> (usa os repositórios de uma pasta em vez da configuração);
/// <c>--catalogo</c> / <c>--galeria &lt;pasta&gt;</c> (design system); <c>--galeria-principal &lt;pasta&gt;</c> (janela principal com dados de exemplo).
/// </summary>
public sealed record ModoDeInicio(bool Galeria, string? PastaDaGaleria, string? PastaDeProjetos = null, string? PastaDaGaleriaPrincipal = null)
{
    public bool Normal => !Galeria && !GaleriaPrincipal;
    public bool GaleriaPrincipal => PastaDaGaleriaPrincipal is not null;

    public static ModoDeInicio Ler(string[] argumentos)
    {
        var projetos = Valor(argumentos, "--projetos");
        var principal = Valor(argumentos, "--galeria-principal");
        if (principal is not null) return new ModoDeInicio(false, null, null, principal);
        var galeria = Valor(argumentos, "--galeria");
        return galeria is not null
            ? new ModoDeInicio(true, galeria, projetos)
            : new ModoDeInicio(argumentos.Contains("--catalogo"), null, projetos);
    }

    static string? Valor(string[] argumentos, string nome)
    {
        var indice = Array.IndexOf(argumentos, nome);
        return indice >= 0 && indice + 1 < argumentos.Length ? argumentos[indice + 1] : null;
    }
}

/// <summary>Toda a ligação de dependências do app.</summary>
public static class ComposicaoDoApp
{
    internal static PastaDeDados PastaDoGitStation() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitStation"));

    public static ServiceProvider Montar(ModoDeInicio modo, PastaDeDados? pastaEscolhida = null, ILoggerFactory? log = null)
    {
        // As galerias trocam de tema sem parar: usam pasta própria para não mexer no tema salvo do usuário.
        var temporaria = !modo.Normal;
        var pasta = temporaria ? new PastaDeDados(Path.Combine(Path.GetTempPath(), "gitstation-galeria")) : pastaEscolhida ?? PastaDoGitStation();
        var servicos = new ServiceCollection();
        servicos.AddSingleton(log ?? NullLoggerFactory.Instance);
        servicos.AddSingleton(modo);
        EscolherProjetos(servicos, modo);
        servicos.TryAddSingleton<IConfiguracaoDeProjetos>(_ => new ConfiguracaoDeProjetos(pasta, () => new CatalogoDeProjetos()));
        servicos.AddSingleton<IAmbienteSsh, AmbienteSshConfigurado>();
        servicos.AddGitStationCore(pasta);
        servicos.AddSingleton<GitStation.Core.Operacoes.Checkout.AlinhamentoDeCheckout>();
        AdicionarAparencia(servicos, pasta);
        AdicionarTelas(servicos, pasta, modo);
        AdicionarJanelaPrincipal(servicos, pasta, modo);
        if (modo.Galeria) AdicionarGaleria(servicos);
        if (modo.GaleriaPrincipal) AdicionarGaleriaPrincipal(servicos);
        return servicos.BuildServiceProvider();
    }

    // Registrado antes do Core, que só põe a configuração real se ninguém pôs outra (TryAdd).
    static void EscolherProjetos(IServiceCollection servicos, ModoDeInicio modo)
    {
        if (modo.GaleriaPrincipal)
            servicos.AddSingleton<IConfiguracaoDeProjetos>(_ => new ConfiguracaoDeExemplo(comWorktrees: true));
        else if (modo.PastaDeProjetos is { } pasta)
            servicos.AddSingleton<IConfiguracaoDeProjetos>(_ => ConfiguracaoDeTeste(pasta));
    }

    static ConfiguracaoDeProjetos ConfiguracaoDeTeste(string pasta)
    {
        var completa = Path.GetFullPath(pasta);
        var destino = Path.Combine(Path.GetTempPath(), "gitstation-projetos-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(completa)))[..8]);
        var configuracao = new ConfiguracaoDeProjetos(new PastaDeDados(destino));
        configuracao.Salvar(CatalogoDePasta.Criar(completa));
        return configuracao;
    }

    static void AdicionarAparencia(IServiceCollection servicos, PastaDeDados pasta)
    {
        servicos.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        servicos.AddSingleton<ICatalogoDeTemas, CatalogoDeTemas>();
        servicos.AddSingleton<IAplicadorDeTema, AplicadorDeTemaWpf>();
        servicos.AddSingleton<IServicoDeTema, ServicoDeTema>();
        servicos.AddSingleton<IArmazenamento<PreferenciasDeTema>>(
            new Armazenamento<PreferenciasDeTema>(pasta, "tema", padrao: () => new PreferenciasDeTema(CatalogoDeTemas.IdEscuro)));
        servicos.AddSingleton<IArmazenamento<ArquivoDeTemasPrivados>>(
            new Armazenamento<ArquivoDeTemasPrivados>(pasta, "temas-privados", padrao: () => new ArquivoDeTemasPrivados([])));
        servicos.AddSingleton<CarregadorDeTemasPrivados>();
        servicos.AddModulo<AparenciaModulo>();
    }

    static void AdicionarTelas(IServiceCollection servicos, PastaDeDados pasta, ModoDeInicio modo)
    {
        // O resumo de lote vai para a Saída da janela principal; confirmações e erros seguem como diálogos.
        servicos.AddSingleton<ServicoDeDialogos>();
        servicos.AddSingleton(sp => new DialogosComResumoNaSaida(sp.GetRequiredService<ServicoDeDialogos>(), sp.GetRequiredService<SaidaDeOperacoes>()));
        servicos.AddSingleton<IServicoDeDialogos>(sp => sp.GetRequiredService<DialogosComResumoNaSaida>());
        servicos.AddSingleton(sp => new AtividadeDaSessao(sp.GetRequiredService<DialogosComResumoNaSaida>(),
            arquivo: modo.Normal ? new Armazenamento<RegistroDeAtividade[]>(pasta, "atividades", padrao: () => []) : null));
        servicos.AddSingleton<IServicoDeJanelas, ServicoDeJanelas>();
        servicos.AddTransient<PaletaDeComandosViewModel>();
        servicos.AddSingleton(sp => new ContextoDeJanela(
            sp.GetRequiredService<IServicoDeTema>(), sp.GetRequiredService<PaletaDeComandosViewModel>,
            sp.GetRequiredService<ServicoDeTransicao>(), sp.GetRequiredService<ServicoDeAtalhos>(),
            modo.Normal ? new LembrarJanela(sp.GetRequiredService<PreferenciasDaJanelaServico>()) : null));
        servicos.AddSingleton<ServicoDeTransicao>();
    }

    static void AdicionarJanelaPrincipal(IServiceCollection servicos, PastaDeDados pasta, ModoDeInicio modo)
    {
        servicos.AddSingleton<IArmazenamento<PreferenciasDaJanela>>(
            new Armazenamento<PreferenciasDaJanela>(pasta, PreferenciasDaJanela.Nome, padrao: () => new PreferenciasDaJanela()));
        servicos.AddSingleton<PreferenciasDaJanelaServico>();
        // Fábrica: o texto é lido depois que o idioma da interface foi aplicado.
        servicos.AddSingleton(_ => new OrigemDosProjetos(
            modo.PastaDeProjetos is { } p ? Localizacao.Textos.Formatar("OrigemPastaDeTeste", Path.GetFullPath(p)) : modo.GaleriaPrincipal ? Localizacao.Textos.Ler("OrigemDadosDeExemplo") : null));
        servicos.AddSingleton<PedidosDaJanela>();
        servicos.AddSingleton<AcoesGit>();
        servicos.AddSingleton<AcoesDoProjeto>();
        servicos.AddSingleton<AcoesGitAvancadas>();
        servicos.AddSingleton<Modulos.Worktrees.AcoesDeWorktrees>();
        servicos.AddSingleton<Modulos.Worktrees.EditorDeCodigo>();
        servicos.TryAddSingleton<GitStation.Core.Diff.ServicoDiff>();
        servicos.TryAddSingleton<GitStation.Core.Diff.RoteadorDeDiff>();
        servicos.TryAddSingleton<Modulos.Diff.Monaco.ServicoDoTemaDoEditor>();
        servicos.TryAddSingleton<Modulos.Diff.JanelaDiff.Fabrica>();
        servicos.TryAddSingleton<Modulos.Diff.AcoesEmArquivosLocais>();
        servicos.TryAddSingleton<GitStation.Core.Diff.ServicoConflito>();
        servicos.TryAddSingleton<Modulos.Diff.Conflito.JanelaConflito.Fabrica>();
        servicos.AddSingleton<GitStation.Core.Interacao.IResolvedorDeConflitos, ResolvedorDeConflitosWpf>();
        servicos.AddModulo<ComandosDaJanelaModulo>();
        servicos.AddModulo<ComandosDoProjetoModulo>();
        servicos.AddModulo<Modulos.Worktrees.ComandosDeWorktreesModulo>();
        servicos.AddCherryPickTelas();
        servicos.AddConfiguracoesApp();
        servicos.AddSingleton<IArmazenamento<PreferenciasDeAparencia>>(
            new Armazenamento<PreferenciasDeAparencia>(pasta, PreferenciasDeAparencia.Nome, padrao: () => new PreferenciasDeAparencia()));
        servicos.AddSingleton<IPreferenciasDeAparencia, ServicoDePreferencias>();
        servicos.AddSingleton<AjusteDeDestaque>();
        servicos.AddSingleton<IAjusteDeTema>(sp => sp.GetRequiredService<AjusteDeDestaque>());
        servicos.AddSingleton<IDetectorDoSistema, DetectorDoWindows>();
        servicos.AddSingleton<IAplicadorDeMedidas, AplicadorDeMedidasWpf>();
        servicos.AddSingleton<ServicoDeAparencia>();
        servicos.AddSingleton<Icones.ServicoDeIcones>();
        servicos.AddSingleton<ServicoDeAtalhos>();
        servicos.AddSingleton<Inicializacao.IReinicioDoApp, Inicializacao.ReinicioDoApp>();
        servicos.AddTransient<PersonalizacaoViewModel>();
        servicos.AddSingleton<ISeletorDeImagem, SeletorDeImagemWindows>();
        servicos.AddTransient<IconesViewModel>();
        servicos.AddModulo<PersonalizacaoModulo>();
        servicos.AddSobreAtualizacoes(gitStation: true);
        servicos.AddSingleton<GradeDeProjetosViewModel>();
        if (!modo.GaleriaPrincipal) servicos.AddSingleton<LeitorDePullRequest>();
        servicos.AddSingleton<BarraLateralViewModel>();
        servicos.AddSingleton<SaidaViewModel>();
        servicos.AddSingleton<BarraDeAcoesViewModel>();
        servicos.AddSingleton<JanelaPrincipalViewModel>();
        servicos.AddSingleton<JanelaPrincipal>();
        servicos.AddJanela<JanelaDeCheckout>(AcoesGit.JanelaDeCheckout);
        servicos.AddJanela<Modulos.Branches.JanelaCompararBranches>(Modulos.Branches.JanelaCompararBranches.Id);
        servicos.AddJanela<Modulos.Branches.JanelaDeBranches>(Modulos.Branches.JanelaDeBranches.Id);
        servicos.AddJanela<JanelaDeStash>(AcoesGit.JanelaDeStash);
        servicos.AddJanela<JanelaDeStashPop>(AcoesGit.JanelaDeStashPop);
        servicos.AddJanela<Modulos.Patch.JanelaAplicarPatch>(Modulos.Patch.JanelaAplicarPatch.Id);
        servicos.AddJanela<Modulos.RebaseInterativo.JanelaRebaseInterativo>(Modulos.RebaseInterativo.JanelaRebaseInterativo.Id, independente: true);
        servicos.AddJanela<Modulos.Worktrees.JanelaDeWorktrees>(Modulos.Worktrees.JanelaDeWorktrees.Id);
        servicos.AddJanela<Modulos.Worktrees.JanelaNovaWorktree>(Modulos.Worktrees.JanelaNovaWorktree.Id);
        servicos.AddJanela<Modulos.Worktrees.JanelaRemoverWorktree>(Modulos.Worktrees.JanelaRemoverWorktree.Id);
        servicos.AddJanela<Modulos.Worktrees.JanelaNovaWorktreeEmLote>(Modulos.Worktrees.JanelaNovaWorktreeEmLote.Id);
        servicos.AddJanela<JanelaDeBisect>(JanelaDeBisect.Id);
        servicos.AddJanela<JanelaDeDecisaoDeConflito>(ResolvedorDeConflitosWpf.JanelaId, independente: true);
        servicos.AddTransient<PainelDeProjetos>();
        servicos.AddModuloOperacoesLote();
    }

    static void AdicionarGaleria(IServiceCollection servicos)
    {
        servicos.AddModulo<ComandosDeExemploModulo>();
        servicos.AddSingleton<JanelaDaGaleria>();
        servicos.AddSingleton<RoteiroDaGaleria>();
        servicos.AddJanela<JanelaDeExemplo>(JanelaDeExemplo.Id);
    }

    static void AdicionarGaleriaPrincipal(IServiceCollection servicos)
    {
        servicos.AddSingleton<ILeitorDeSituacao, LeitorDeExemplo>();
        servicos.AddSingleton<ILeitorDeUltimoCommit, LeitorDeUltimoCommitDeExemplo>();
        servicos.AddSingleton<RoteiroDaJanelaPrincipal>();
        servicos.AddSingleton<RoteiroDeIconesELayouts>();
        servicos.AddSingleton<RoteiroDoLayoutOpcional>();
        servicos.AddSingleton<RoteiroDeParidadeGit>();
        servicos.AddSingleton<RoteiroDoAplicarPatch>();
        servicos.AddSingleton<VerificacaoDeConflitoEDiff>();
    }
}
