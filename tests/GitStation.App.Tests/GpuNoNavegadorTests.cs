using System.IO;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Armazenamento;
using GitStation.Core.Configuracoes;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;

namespace GitStation.App.Tests;

public sealed class GpuNoNavegadorTests
{
    [Fact]
    public void Argumentos_do_ambiente_seguem_a_opcao()
    {
        AmbienteMonaco.Argumentos(true).Should().EndWith(" --in-process-gpu");
        AmbienteMonaco.Argumentos(false).Should().NotContain("--in-process-gpu");
    }

    [Fact]
    public void Cada_valor_da_opcao_usa_um_perfil_proprio_e_o_desligado_e_o_de_sempre()
    {
        var pasta = Path.Combine("C:", "dados", "WebView2");
        AmbienteMonaco.Perfil(pasta, false).Should().Be(pasta);
        AmbienteMonaco.Perfil(pasta, true).Should().NotBe(pasta).And.StartWith(pasta);
        AmbienteMonaco.Argumentos(false).Should().Contain("--disable-background-networking");
    }

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.BrowserProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive, false)]
    [InlineData(CoreWebView2ProcessFailedKind.UtilityProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.FrameRenderProcessExited, false)]
    public void So_a_saida_do_navegador_ou_da_pagina_para_o_editor(CoreWebView2ProcessFailedKind tipo, bool parou) =>
        PonteMonaco.EditorParou(tipo).Should().Be(parou);

    [Fact]
    public void Opcao_vem_desligada_em_arquivo_antigo_e_grava_ligada()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-gpu-");
            try
            {
                File.WriteAllText(Path.Combine(dados.FullName, "configuracoes.json"), """{ "Git": { "FerramentaDeDiff": "interno", "FetchMinutos": 10 } }""");
                using (var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName)))
                {
                    servicos.GetRequiredService<ServicoDeConfiguracoes>().Atual.Git.EditorGpuNoNavegador.Should().BeFalse();
                    var modelo = servicos.GetRequiredService<ConfiguracoesViewModel>();
                    modelo.EditorGpuNoNavegador.Should().BeFalse();
                    modelo.EditorGpuNoNavegador = true;
                    modelo.TemAlteracoesPendentes.Should().BeTrue();
                    modelo.SalvarCommand.Execute(null);
                    modelo.MensagemEhErro.Should().BeFalse(modelo.Mensagem);
                }

                using var reaberto = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                reaberto.GetRequiredService<ServicoDeConfiguracoes>().Atual.Git.EditorGpuNoNavegador.Should().BeTrue();
                reaberto.GetRequiredService<ConfiguracoesViewModel>().EditorGpuNoNavegador.Should().BeTrue();
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }
}
