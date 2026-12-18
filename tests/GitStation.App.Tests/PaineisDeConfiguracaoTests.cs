using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Atualizacao;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class PaineisDeConfiguracaoTests
{
    sealed class OpcoesDeTipografia
    {
        public bool LigadurasNoEditor { get; set; }
    }

    [Fact]
    public void Operadores_da_amostra_acompanham_a_opcao_de_ligaduras()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new GitStation.App.Modulos.Personalizacao.PainelDeAparencia();
            var amostra = (Border)painel.FindName("AmostraDoEditor");
            var linha = (TextBlock)((StackPanel)amostra.Child).Children[4];
            var operador = linha.Inlines.OfType<Run>().First(run => run.Text.Contains("=>", StringComparison.Ordinal));

            foreach (var ligadas in new[] { false, true, false })
            {
                painel.DataContext = new OpcoesDeTipografia { LigadurasNoEditor = ligadas };
                painel.Measure(new Size(720, double.PositiveInfinity));
                painel.Arrange(new Rect(painel.DesiredSize));
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                Typography.GetContextualAlternates(operador).Should().Be(ligadas);
                Typography.GetStandardLigatures(operador).Should().Be(ligadas);
            }
        });
    }

    [Fact]
    public void Previa_do_editor_quebra_para_baixo_quando_as_opcoes_nao_cabem_lado_a_lado()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new GitStation.App.Modulos.Personalizacao.PainelDeAparencia();
            var opcoes = (WrapPanel)painel.FindName("OpcoesDoEditor");
            var amostra = (FrameworkElement)painel.FindName("AmostraDoEditor");

            double PosicaoDaAmostra(double largura)
            {
                opcoes.Measure(new Size(largura, double.PositiveInfinity));
                opcoes.Arrange(new Rect(0, 0, largura, opcoes.DesiredSize.Height));
                return amostra.TranslatePoint(new Point(0, 0), opcoes).Y;
            }

            var ladoALado = PosicaoDaAmostra(720);
            PosicaoDaAmostra(435).Should().BeGreaterThan(ladoALado);
        });
    }

    [Fact]
    public void Checkout_comeca_centralizado_sem_auto_stash_nem_sugestoes_no_foco_inicial()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-checkout-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = new JanelaDeCheckout(servicos.GetRequiredService<ContextoDeJanela>());
                janela.Receber(new PedidoDeCheckout(["develop"], ["projeto"]));
                ((CheckBox)janela.FindName("AutoStash")).IsChecked.Should().BeFalse();
                ((CampoComSugestoes)janela.FindName("Branch")).SugerirAoFocar.Should().BeFalse();
                janela.WindowStartupLocation.Should().Be(WindowStartupLocation.CenterOwner);
                janela.Close();
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Linha_de_projeto_distingue_fonte_configurada_de_projeto_sem_fonte()
    {
        var projeto = new Projeto("core", @"C:\core");
        new LinhaDeProjeto(projeto, "Framework").FonteDaVersao.Should().Be("Sem fonte configurada");
        var linha = new LinhaDeProjeto(projeto with { FonteDaVersao = new("pom.xml", "version") }, "Framework");
        linha.FonteDaVersao.Should().Be("pom.xml · version");
        linha.Versao.Should().Be("Lendo…");
        linha.Versao = "5.055-1";
        linha.Versao.Should().Be("5.055-1");
    }

    [Fact]
    public void Instrucoes_de_ssh_acompanham_o_cliente_selecionado()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-ssh-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var modelo = servicos.GetRequiredService<ConfiguracoesViewModel>();

                modelo.AjudaDoClienteSsh.Should().Contain("próprio Git");
                modelo.SshSelecionado = modelo.ClientesSsh.Single(opcao => opcao.Id == nameof(GitStation.Core.Configuracoes.ClienteSsh.OpenSsh));
                modelo.AjudaDoClienteSsh.Should().Contain("ssh-agent");
                modelo.SshSelecionado = modelo.ClientesSsh.Single(opcao => opcao.Id == nameof(GitStation.Core.Configuracoes.ClienteSsh.Plink));
                modelo.AjudaDoClienteSsh.Should().Contain(".ppk do TortoiseGit");
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Atualizacoes_e_projetos_abrem_dentro_das_configuracoes()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-config-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var atualizador = new ServicoDeInstalacoes(new SemInstalador(), new(null, null), Path.Combine(dados.FullName, "atualizacao.json"), "0.1.7");
                var janela = new JanelaDeConfiguracoes(servicos.GetRequiredService<ContextoDeJanela>(),
                    servicos.GetRequiredService<ConfiguracoesViewModel>(), servicos.GetRequiredService<GitStation.App.Modulos.Personalizacao.IconesViewModel>(),
                    new SobreViewModel(atualizador, ModoDeInicio.Ler([])),
                    servicos.GetRequiredService<PainelDeProjetos>(), servicos.GetRequiredService<PainelDeGrupos>(), servicos.GetRequiredService<PainelTransferencia>());
                var preferencias = servicos.GetRequiredService<GitStation.Core.Personalizacao.IPreferenciasDeAparencia>();
                var configuracoes = (ConfiguracoesViewModel)janela.DataContext;
                var notificacoesDeAparencia = 0;
                try
                {
                    var painelGit = (ScrollViewer)janela.FindName("Painel1");
                    var rotuloDaPasta = (TextBlock)janela.FindName("RotuloDaPastaDasWorktrees");
                    var campoDaPasta = (TextBox)janela.FindName("CampoDaPastaDasWorktrees");
                    painelGit.Measure(new Size(760, 600));
                    painelGit.Arrange(new Rect(0, 0, 760, 600));
                    campoDaPasta.ActualWidth.Should().BeApproximately(520, 1);
                    campoDaPasta.TranslatePoint(new Point(0, 0), rotuloDaPasta).X.Should().BeApproximately(0, 1);

                    var atualizacoes = (PainelDeAtualizacoes)janela.FindName("PainelAtualizacoes");
                    var projetos = (ContentControl)janela.FindName("PainelProjetos");
                    var salvar = (Button)janela.FindName("SalvarConfig");
                    janela.Receber(JanelaDeConfiguracoes.SecaoAtualizacoes);
                    atualizacoes.Visibility.Should().Be(Visibility.Visible);
                    atualizacoes.DataContext.Should().BeOfType<SobreViewModel>();
                    projetos.Visibility.Should().Be(Visibility.Collapsed);
                    salvar.Visibility.Should().Be(Visibility.Collapsed);

                    janela.Receber(JanelaDeConfiguracoes.SecaoProjetos);
                    projetos.Visibility.Should().Be(Visibility.Visible);
                    projetos.Content.Should().BeOfType<PainelDeProjetos>();
                    atualizacoes.Visibility.Should().Be(Visibility.Collapsed);
                    janela.Receber(JanelaDeConfiguracoes.SecaoGrupos);
                    var grupos = (ContentControl)janela.FindName("PainelGrupos");
                    grupos.Visibility.Should().Be(Visibility.Visible);
                    grupos.Content.Should().BeOfType<PainelDeGrupos>();
                    projetos.Visibility.Should().Be(Visibility.Collapsed);
                    janela.Receber(JanelaDeConfiguracoes.SecaoTransferencia);
                    var transferencia = (ContentControl)janela.FindName("PainelTransferenciaConteudo");
                    transferencia.Visibility.Should().Be(Visibility.Visible);
                    transferencia.Content.Should().BeOfType<PainelTransferencia>();
                    salvar.Visibility.Should().Be(Visibility.Collapsed);

                    configuracoes.TemAlteracoesPendentes.Should().BeFalse();
                    configuracoes.SalvarCommand.CanExecute(null).Should().BeFalse();
                    configuracoes.FetchMinutos = "40";
                    configuracoes.TemAlteracoesPendentes.Should().BeTrue();
                    configuracoes.SalvarCommand.CanExecute(null).Should().BeTrue();
                    configuracoes.DescartarCommand.Execute(null);
                    configuracoes.TemAlteracoesPendentes.Should().BeFalse();
                    configuracoes.Checkout.AdicionarCommand.Execute(null);
                    configuracoes.Checkout.Regras[0].Nome = "Regra nova";
                    configuracoes.SalvarCommand.CanExecute(null).Should().BeTrue();
                    configuracoes.DescartarCommand.Execute(null);

                    // A Personalização virou seções das Configurações (sem janela à parte).
                    janela.Receber(JanelaDeConfiguracoes.SecaoAparencia);
                    var aparencia = (GitStation.App.Modulos.Personalizacao.PainelDeAparencia)janela.FindName("Aparencia");
                    ((FrameworkElement)janela.FindName("Painel5")).Visibility.Should().Be(Visibility.Visible);
                    aparencia.DataContext.Should().BeOfType<GitStation.App.Modulos.Personalizacao.PersonalizacaoViewModel>();
                    salvar.Visibility.Should().Be(Visibility.Visible, "a opção de Saída é manual");
                    salvar.IsEnabled.Should().BeFalse();
                    var estado = (TextBlock)janela.FindName("EstadoDaPersonalizacao");
                    estado.Text.Should().BeEmpty();
                    configuracoes.Aparencia.ReduzirMovimento = !configuracoes.Aparencia.ReduzirMovimento;
                    estado.Text.Should().Be("Personalização salva automaticamente.");
                    salvar.IsEnabled.Should().BeFalse();
                    configuracoes.SaidaRecolhida = !configuracoes.SaidaRecolhida;
                    salvar.IsEnabled.Should().BeTrue();
                    configuracoes.SalvarCommand.Execute(null);
                    salvar.IsEnabled.Should().BeFalse();
                    configuracoes.Aparencia.DescartarCommand.CanExecute(null).Should().BeTrue();
                    janela.Receber("atalhos");
                    ((FrameworkElement)janela.FindName("PainelAtalhos")).Visibility.Should().Be(Visibility.Visible);
                    salvar.Visibility.Should().Be(Visibility.Collapsed);
                    janela.Receber("icones");
                    ((FrameworkElement)janela.FindName("PainelIcones")).Visibility.Should().Be(Visibility.Visible);
                    salvar.Visibility.Should().Be(Visibility.Collapsed, "os ícones gravam sozinhos");
                    var estadoDosIcones = (TextBlock)janela.FindName("EstadoDosIcones");
                    estadoDosIcones.Text.Should().BeEmpty();
                    var icones = (GitStation.App.Modulos.Personalizacao.IconesViewModel)estadoDosIcones.DataContext;
                    icones.AplicarNoMenuEPilulas = !icones.AplicarNoMenuEPilulas;
                    estadoDosIcones.Text.Should().Be("Personalização salva automaticamente.");
                    configuracoes.Aparencia.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == string.Empty) notificacoesDeAparencia++;
                    };
                    preferencias.Alterar(p => p with { ReduzirMovimento = !p.ReduzirMovimento });
                    notificacoesDeAparencia.Should().Be(1);
                }
                finally
                {
                    if (configuracoes.TemAlteracoesPendentes) configuracoes.DescartarCommand.Execute(null);
                    janela.Close();
                }
                preferencias.Alterar(p => p with { ReduzirMovimento = !p.ReduzirMovimento });
                notificacoesDeAparencia.Should().Be(1, "a aparência da janela fechada não recebe mudanças novas");
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Aviso_automatico_mostra_falha_de_gravacao_e_confirma_quando_consegue_gravar()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-gravacao-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var modelo = servicos.GetRequiredService<ConfiguracoesViewModel>().Aparencia;
                var bloqueio = Directory.CreateDirectory(Path.Combine(dados.FullName, "aparencia.json"));
                var fonte = modelo.TamanhoDoEditor + 1;

                modelo.TamanhoDoEditor = fonte;
                modelo.ErroDeGravacao.Should().BeTrue();
                modelo.AvisoDeGravacao.Should().StartWith("Não foi possível salvar automaticamente.");
                bloqueio.Delete();
                modelo.TamanhoDoEditor = fonte;
                modelo.ErroDeGravacao.Should().BeFalse();
                modelo.AvisoDeGravacao.Should().Be("Personalização salva automaticamente.");
                File.Exists(bloqueio.FullName).Should().BeTrue();
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    sealed class SemInstalador : IFabricaDeGerente
    {
        public IGerenteDeInstalacao? Criar(string? origem, string? canal) => null;
    }
}
