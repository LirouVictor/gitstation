using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Inicializacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Atualizacao;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.Configuracoes;
using GitStation.Core.Armazenamento;
using GitStation.Core.Configuracoes;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class WebViewEDiffTests
{
    sealed class SemInstalador : IFabricaDeGerente
    {
        public IGerenteDeInstalacao? Criar(string? origem, string? canal) => null;
    }

    [Theory]
    [InlineData("WinMergeU.exe", FerramentasDeDiff.WinMerge)]
    [InlineData("WINMERGE.exe", FerramentasDeDiff.WinMerge)]
    [InlineData("TortoiseGitProc.exe", FerramentasDeDiff.Tortoise)]
    [InlineData("Meu Diff.exe", FerramentasDeDiff.Personalizada)]
    public void Externo_valido_dispensa_aviso_e_preserva_integracao_ao_reabrir(string nome, string tipo)
    {
        var dados = Directory.CreateTempSubdirectory("gs-detectar-");
        try
        {
            var pasta = new PastaDeDados(dados.FullName);
            var exe = Path.Combine(dados.FullName, nome);
            File.WriteAllText(exe, "");
            var config = new ServicoDeConfiguracoes(pasta);
            JanelaWebView.MostrarAviso(new(), config.Atual, () => null).Should().BeTrue();
            config.Salvar(new()
            {
                Git = new() { FerramentaDeDiff = FerramentasDeDiff.Personalizada },
                Caminhos = new() { ExecutavelDiff = exe },
            }).EhOk.Should().BeTrue();
            var salvo = new ServicoDeConfiguracoes(pasta).Atual;
            salvo.Git.FerramentaDeDiff.Should().Be(tipo);
            JanelaWebView.MostrarAviso(new(), salvo, () => null).Should().BeFalse();
            JanelaWebView.MostrarAviso(new(), salvo with { Git = new() }, () => null).Should().BeTrue();
            if (tipo == FerramentasDeDiff.Tortoise) salvo.Caminhos.TortoiseGit.Should().Be(dados.FullName);
            if (tipo == FerramentasDeDiff.WinMerge) salvo.Caminhos.WinMerge.Should().Be(exe);
            if (tipo == FerramentasDeDiff.Personalizada)
            {
                File.Delete(exe);
                JanelaWebView.MostrarAviso(new(), salvo, () => null).Should().BeTrue();
            }
        }
        finally { dados.Delete(true); }
    }

    [Fact]
    public void Detecta_runtime_e_recusa_executavel_sem_assinatura()
    {
        JanelaWebView.Necessario(() => null).Should().BeTrue();
        JanelaWebView.Necessario(() => "135.0.1").Should().BeFalse();
        InstaladorWebView.AssinadoPelaMicrosoft(typeof(WebViewEDiffTests).Assembly.Location).Should().BeFalse();
        if (Environment.GetEnvironmentVariable("GS_BOOTSTRAPPER_WEBVIEW") is { Length: > 0 } exe)
            InstaladorWebView.AssinadoPelaMicrosoft(exe).Should().BeTrue();
    }

    [Fact]
    public void Aviso_permite_continuar_configurar_e_tentar_novamente_sem_instalar_no_computador()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gs-aviso-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                servicos.GetRequiredService<Tema.IServicoDeTema>().Iniciar();
                var contexto = servicos.GetRequiredService<ContextoDeJanela>();
                var instalacoes = 0;
                Task Instalar(CancellationToken _) => ++instalacoes == 1 ? Task.FromException(new IOException("offline")) : Task.CompletedTask;
                JanelaWebView Abrir()
                {
                    var janela = new JanelaWebView(contexto, servicos.GetRequiredService<PreferenciasDaJanelaServico>(), Instalar, () => instalacoes == 2 ? "135" : null);
                    janela.Show();
                    return janela;
                }
                void Clicar(Button botao) => botao.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var primeira = Abrir();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (Environment.GetEnvironmentVariable("GS_CAPTURAS_WEBVIEW") is not null) await Task.Delay(650);
                Capturar(primeira, "aviso");
                Clicar(primeira.Continuar);
                primeira.AbrirConfiguracoes.Should().BeFalse();
                var preferencias = servicos.GetRequiredService<PreferenciasDaJanelaServico>();
                preferencias.Valor.OcultarAvisoWebView.Should().BeFalse();
                var ocultar = Abrir();
                ocultar.NaoMostrar.IsChecked = true;
                Clicar(ocultar.Continuar);
                using var reaberto = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var salvo = reaberto.GetRequiredService<PreferenciasDaJanelaServico>().Valor;
                salvo.OcultarAvisoWebView.Should().BeTrue();
                JanelaWebView.MostrarAviso(salvo, new(), () => null).Should().BeFalse();
                var segunda = Abrir();
                Clicar(segunda.Configurar);
                segunda.AbrirConfiguracoes.Should().BeTrue();
                instalacoes.Should().Be(0);
                var terceira = Abrir();
                Clicar(terceira.Instalar);
                terceira.Estado.Text.Should().Contain("offline");
                terceira.Configurar.IsEnabled.Should().BeTrue();
                Clicar(terceira.Instalar);
                terceira.IsVisible.Should().BeFalse();
                instalacoes.Should().Be(2);
            }
            finally { dados.Delete(true); }
        });
    }

    [Fact]
    public void Configuracao_personalizada_aceita_so_o_exe_e_persiste_argumentos()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gs-diff-");
            try
            {
                var pasta = new PastaDeDados(dados.FullName);
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), pasta);
                servicos.GetRequiredService<Tema.IServicoDeTema>().Iniciar();
                var atualizador = new ServicoDeInstalacoes(new SemInstalador(), new(null, null), Path.Combine(dados.FullName, "atualizacao.json"), "0.1.7");
                var janela = new JanelaDeConfiguracoes(servicos.GetRequiredService<ContextoDeJanela>(),
                    servicos.GetRequiredService<ConfiguracoesViewModel>(), servicos.GetRequiredService<GitStation.App.Modulos.Personalizacao.IconesViewModel>(),
                    new SobreViewModel(atualizador, ModoDeInicio.Ler([])),
                    servicos.GetRequiredService<PainelDeProjetos>(), servicos.GetRequiredService<PainelDeGrupos>(), servicos.GetRequiredService<PainelTransferencia>());
                var modelo = (ConfiguracoesViewModel)janela.DataContext;
                janela.Show();
                try
                {
                    modelo.Diffs.Select(d => d.Nome).Should().Equal("GitStation (interno)", "Ferramenta externa");
                    janela.Receber(JanelaDeConfiguracoes.ConfigurarDiffExterno);
                    modelo.DiffPersonalizado.Should().BeTrue();
                    modelo.SalvarCommand.Execute(null);
                    modelo.MensagemEhErro.Should().BeTrue();
                    var winmerge = Path.Combine(dados.FullName, "WinMergeU.exe");
                    File.WriteAllText(winmerge, "");
                    modelo.ExecutavelDiff = winmerge;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    janela.ArgumentosManuais.IsVisible.Should().BeFalse();
                    modelo.DicaDaFerramenta.Should().Contain("WinMerge");
                    modelo.SalvarCommand.Execute(null);
                    new ServicoDeConfiguracoes(pasta).Atual.Git.FerramentaDeDiff.Should().Be(FerramentasDeDiff.WinMerge);
                    if (Environment.GetEnvironmentVariable("GS_CAPTURAS_WEBVIEW") is not null) await Task.Delay(650);
                    Capturar(janela, "winmerge");
                    modelo.ExecutavelDiff = Environment.ProcessPath!;
                    modelo.SalvarCommand.Execute(null);
                    modelo.MensagemEhErro.Should().BeFalse(modelo.Mensagem);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    janela.OpcoesDoDiff.IsVisible.Should().BeTrue();
                    janela.ArgumentosManuais.IsVisible.Should().BeTrue();
                    if (Environment.GetEnvironmentVariable("GS_CAPTURAS_WEBVIEW") is not null) await Task.Delay(650);
                    Capturar(janela, "externa");
                    modelo.ArgumentosDiff = "--wait --diff {left} {right}";
                    modelo.ArgumentosConflito = "--merge {local} {remote} {base} {merged}";
                    modelo.TemAlteracoesPendentes.Should().BeTrue();
                    modelo.SalvarCommand.Execute(null);
                    var salvo = new ServicoDeConfiguracoes(pasta).Atual;
                    salvo.Git.FerramentaDeDiff.Should().Be(FerramentasDeDiff.Personalizada);
                    salvo.Caminhos.ExecutavelDiff.Should().Be(modelo.ExecutavelDiff);
                    salvo.Caminhos.ArgumentosDiff.Should().Be(modelo.ArgumentosDiff);
                    salvo.Caminhos.ArgumentosConflito.Should().Be(modelo.ArgumentosConflito);
                }
                finally { janela.Close(); }
            }
            finally { dados.Delete(true); }
        });
    }

    static void Capturar(Window janela, string nome)
    {
        if (Environment.GetEnvironmentVariable("GS_CAPTURAS_WEBVIEW") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        janela.UpdateLayout();
        var elemento = (FrameworkElement)VisualTreeHelper.GetChild(janela, 0);
        var dpi = VisualTreeHelper.GetDpi(elemento);
        var imagem = new RenderTargetBitmap((int)Math.Ceiling(elemento.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(elemento.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        imagem.Render(elemento);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var arquivo = File.Create(Path.Combine(pasta, nome + ".png"));
        png.Save(arquivo);
    }
}
