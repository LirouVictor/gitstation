using System.IO;
using System.Windows;
using GitStation.App.Galeria;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Tema;
using GitStation.Core.Atualizacao;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App;

public partial class App : Application
{
    private ServiceProvider? _servicos;
    private Inicializacao.InstanciaUnica? _instancia;
    private Task<Inicializacao.RegistroEmArquivo>? _registro;
    private readonly Inicializacao.MedidorDeInicio _medidor = new();
    private GitStation.Core.Inicializacao.ArgumentosDoApp _argumentos = GitStation.Core.Inicializacao.ArgumentosDoApp.Ler([]);

    private Inicializacao.FabricaDeLogTardia? FabricaDeLog => _registro is null ? null : new Inicializacao.FabricaDeLogTardia(_registro);

    private GitStation.Core.Armazenamento.PastaDeDados? PastaEscolhida =>
        _argumentos.PastaDeDados is { } p ? new GitStation.Core.Armazenamento.PastaDeDados(p) : null;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        TextoDoBotaoDanger.Aplicar(this);
        _argumentos = GitStation.Core.Inicializacao.ArgumentosDoApp.Ler(e.Args);
        // Galeria automática (com pasta de saída) ou pedido do ambiente: as janelas abrem fora da tela, sem tomar o foco.
        if (GaleriaAutomatica(e.Args) || Controles.JanelasForaDaTela.PedidoPeloAmbiente) Controles.JanelasForaDaTela.Ligar();
        if (Modulos.CherryPick.GaleriaCherryPick.Iniciar(this, e.Args)) return;
        if (Modulos.Diff.GaleriaIconeIniciais.Iniciar(this, e.Args)) return;
        if (Modulos.Instalacoes.GaleriaInstalacoes.Iniciar(this, e.Args)) return;
        if (Modulos.Diff.DemoDiff.Criar(e.Args) is { } demo)
        {
            MainWindow = demo;
            demo.Show();
            return;
        }

        var modo = ModoDeInicio.Ler(e.Args);
        _medidor.Marcar("onstartup");
        if (_argumentos.Ajuda)
        {
            MessageBox.Show(GitStation.Core.Inicializacao.ArgumentosDoApp.Texto, "GitStation", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var pasta = PastaEscolhida ?? ComposicaoDoApp.PastaDoGitStation();
        // Separa o perfil do editor quando --dados isola uma instância de teste.
        if (_argumentos.PastaDeDados is not null)
            Modulos.Diff.Monaco.AmbienteMonaco.PastaDoNavegador ??= Path.Combine(pasta.Caminho, "WebView2");
        if (modo.Normal && !IniciarComoInstanciaUnica(pasta)) return;
        var importacao = modo.Normal && _argumentos.ArquivoDeMedicao is null
            ? new Modulos.Configuracoes.TransferenciaDeConfiguracoes(pasta).AplicarPendente() : null;
        _servicos = ComposicaoDoApp.Montar(modo, pasta, FabricaDeLog);
        if (_servicos.GetService<GitStation.Core.Configuracoes.ServicoDeConfiguracoes>() is { } configuracoes)
            Modulos.Diff.Monaco.AmbienteMonaco.GpuNoNavegador = configuracoes.Atual.Git.EditorGpuNoNavegador;
        if (modo.Normal)
        {
            var saida = _servicos.GetRequiredService<GitStation.Core.Saida.SaidaDeOperacoes>();
            pasta.Recuperacao += copia => saida.Escrever(Localizacao.Textos.Formatar("AppConfigInvalida", copia), GitStation.Core.Saida.TipoDeLinha.Aviso);
        }
        var aparencia = _servicos.GetRequiredService<GitStation.Core.Personalizacao.IPreferenciasDeAparencia>();
        Localizacao.IdiomasDaInterface.Aplicar(aparencia.Valor.IdiomaDaInterface);
        // O StringFormat do WPF formata data e número pelo Language do elemento (en-US por padrão), não pela cultura do Windows.
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(System.Globalization.CultureInfo.CurrentCulture.IetfLanguageTag)));
        if (importacao is { EhOk: true, Valor: { } backup })
            _servicos.GetRequiredService<GitStation.Core.Saida.SaidaDeOperacoes>()
                .Escrever(Localizacao.Textos.Formatar("AppConfigImportadas", backup), GitStation.Core.Saida.TipoDeLinha.Ok);
        _medidor.Marcar("servicos");
        _servicos.GetRequiredService<CarregadorDeTemasPrivados>().Carregar();
        _servicos.GetRequiredService<IServicoDeTema>().Iniciar();
        _servicos.GetRequiredService<Modulos.Personalizacao.ServicoDeAparencia>().Iniciar();
        Icones.ServicoDeIcones.Compartilhado = _servicos.GetRequiredService<Icones.ServicoDeIcones>();
        if (modo.Normal && _argumentos.Tema is { } tema && _servicos.GetRequiredService<ICatalogoDeTemas>().Buscar(tema) is { } escolhido)
            _servicos.GetRequiredService<IServicoDeTema>().Trocar(escolhido.Id, animar: false);
        _medidor.Marcar("tema");

        if (modo.GaleriaPrincipal) IniciarGaleriaPrincipal(_servicos, modo);
        else if (modo.Galeria) IniciarGaleria(_servicos, modo);
        else IniciarNormal(_servicos);
        if (importacao is { EhOk: false })
            MessageBox.Show(MainWindow, importacao.Erro.ToString(), Localizacao.Textos.Ler("AppImportarConfig"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>
    /// Só uma instância por pasta de dados: a segunda pede à primeira que mostre a janela e sai. Também liga o log em arquivo
    /// e a rede de proteção contra exceções. A medição (<c>--medir-inicio</c>) nunca fala com uma instância real.
    /// </summary>
    private bool IniciarComoInstanciaUnica(GitStation.Core.Armazenamento.PastaDeDados pasta)
    {
        if (_argumentos.ArquivoDeMedicao is null)
        {
            _instancia = Inicializacao.InstanciaUnica.Adquirir(pasta.Caminho);
            if (!_instancia.EhPrimeira)
            {
                if (!_argumentos.Minimizado) _instancia.PedirParaMostrar();
                _instancia.Dispose();
                _instancia = null;
                Shutdown();
                return false;
            }

            _instancia.AoPedirJanela = () => Dispatcher.BeginInvoke(TrazerJanelaParaFrente);
            _instancia.IniciarEscuta();
        }

        _registro = Task.Run(() => Inicializacao.RegistroEmArquivo.Abrir(pasta.Caminho));
        var log = FabricaDeLog!.CreateLogger("GitStation");
        new Inicializacao.TratadorGlobalDeErros(log, System.IO.Path.Combine(pasta.Caminho, "logs")).Instalar(this);
        if (log.IsEnabled(LogLevel.Information))
            log.LogInformation("GitStation {Versao} iniciado com dados em {Pasta}", typeof(App).Assembly.GetName().Version, pasta.Caminho);
        return true;
    }

    private void TrazerJanelaParaFrente()
    {
        if (MainWindow is not { } janela) return;
        if (janela.WindowState == WindowState.Minimized) janela.WindowState = WindowState.Normal;
        janela.Show();
        janela.Activate();
    }

    private void IniciarNormal(ServiceProvider servicos)
    {
        var principal = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
        _medidor.Marcar("janela-criada");
        MainWindow = principal;
        if (_argumentos.ArquivoDeMedicao is { } arquivo)
        {
            principal.ShowActivated = false;
            principal.ShowInTaskbar = false;
            principal.ContentRendered += (_, _) => _ = Dispatcher.InvokeAsync(() =>
            {
                _medidor.Marcar("renderizada");
                _medidor.Gravar(arquivo);
                Shutdown();
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        if (_argumentos.ArquivoDeMedicao is null)
        {
            principal.ContentRendered += VerificarEditor;
            void VerificarEditor(object? sender, EventArgs e)
            {
                principal.ContentRendered -= VerificarEditor;
                if (principal.WindowState == WindowState.Minimized)
                {
                    principal.StateChanged += AoRestaurar;
                    return;
                }
                VerificarWebView(principal, servicos);
            }
            void AoRestaurar(object? sender, EventArgs e)
            {
                if (principal.WindowState == WindowState.Minimized) return;
                principal.StateChanged -= AoRestaurar;
                principal.Dispatcher.InvokeAsync(() => VerificarWebView(principal, servicos));
            }
        }
        if (_argumentos.Minimizado) principal.WindowState = WindowState.Minimized;
        principal.Show();
        if (_argumentos.ArquivoDeMedicao is null)
        {
            var verificacao = new VerificacaoAutomatica(servicos.GetRequiredService<ServicoDeInstalacoes>(), principal.Dispatcher,
                principal.InformarVersaoDisponivel);
            principal.Closed += (_, _) => verificacao.Dispose();
        }
    }

    static void VerificarWebView(Window principal, ServiceProvider servicos)
    {
        var preferencias = servicos.GetRequiredService<Modulos.JanelaPrincipal.PreferenciasDaJanelaServico>();
        var config = servicos.GetRequiredService<Core.Configuracoes.ServicoDeConfiguracoes>().Atual;
        if (!principal.IsVisible || !Inicializacao.JanelaWebView.MostrarAviso(preferencias.Valor, config, Modulos.Diff.Monaco.AmbienteMonaco.VersaoDoRuntime)) return;
        var aviso = new Inicializacao.JanelaWebView(servicos.GetRequiredService<Controles.ContextoDeJanela>(),
            preferencias, Inicializacao.InstaladorWebView.InstalarAsync, Modulos.Diff.Monaco.AmbienteMonaco.VersaoDoRuntime) { Owner = principal };
        aviso.ShowDialog();
        if (aviso.AbrirConfiguracoes)
            servicos.GetRequiredService<Core.Interacao.IServicoDeJanelas>().Abrir(Modulos.Configuracoes.JanelaDeConfiguracoes.Id, Modulos.Configuracoes.JanelaDeConfiguracoes.ConfigurarDiffExterno);
    }

    private void IniciarGaleriaPrincipal(ServiceProvider servicos, ModoDeInicio modo)
    {
        var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
        MainWindow = janela;
        janela.ShowActivated = false;
        janela.ShowInTaskbar = false;
        janela.ContentRendered += async (_, _) =>
        {
            var codigo = await servicos.GetRequiredService<RoteiroDaJanelaPrincipal>().ExecutarAsync(janela, Path.GetFullPath(modo.PastaDaGaleriaPrincipal!));
            Shutdown(codigo);
        };
        janela.Show();
    }

    private void IniciarGaleria(ServiceProvider servicos, ModoDeInicio modo)
    {
        var janela = servicos.GetRequiredService<JanelaDaGaleria>();
        MainWindow = janela;
        if (modo.PastaDaGaleria is not { } pasta)
        {
            janela.Show();
            return;
        }

        // Automático: não rouba o foco de quem está usando a máquina.
        janela.ShowActivated = false;
        janela.ShowInTaskbar = false;
        janela.ContentRendered += async (_, _) =>
        {
            var codigo = await servicos.GetRequiredService<RoteiroDaGaleria>().ExecutarAsync(janela, Path.GetFullPath(pasta));
            Shutdown(codigo);
        };
        janela.Show();
    }

    /// <summary>Um <c>--galeria*</c> seguido da pasta onde gravar: roda sozinha, sem ninguém olhando a janela.</summary>
    internal static bool GaleriaAutomatica(IReadOnlyList<string> argumentos) =>
        argumentos.Select((a, i) => (a, i)).Any(p => p.a.StartsWith("--galeria", StringComparison.Ordinal)
            && p.i + 1 < argumentos.Count && !argumentos[p.i + 1].StartsWith("--", StringComparison.Ordinal));

    /// <summary>Ligado pelo <see cref="Inicializacao.ReinicioDoApp"/>: ao sair, abre outra instância.</summary>
    internal bool ReabrirAoSair { get; set; }

    protected override void OnExit(ExitEventArgs e)
    {
        _servicos?.Dispose();
        _instancia?.Dispose();
        if (_registro is { IsCompletedSuccessfully: true }) _registro.Result.Dispose();
        if (ReabrirAoSair) Inicializacao.ReinicioDoApp.AbrirNovaInstancia();
        base.OnExit(e);
    }
}
