using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Armazenamento;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class PreviaDoCommitTests
{
    const string Todos = "Incluir arquivos novos";
    const string Staging = "Somente staging";
    const string Aviso = "Se este campo ficar vazio, os projetos em detached HEAD serão ignorados.";

    [Fact]
    public void Agrupa_arquivos_exibe_nome_e_pasta_e_respeita_escopo_do_diff_e_das_acoes()
    {
        var alterado = new AlvoDeArquivoLocal(@"C:\projetos\loja-core",
            new("src/pasta-com-caminho-longo/servicos/Pedido.cs", TipoAlteracao.Modificado, CodigoStatus: "M "));
        var novo = new AlvoDeArquivoLocal(@"C:\projetos\loja-web", new("Pedido.cs", TipoAlteracao.Novo, CodigoStatus: "??"));
        (AlvoDeArquivoLocal, string)? diffAberto = null;
        ComFormulario([alterado, novo], (alvo, escopo) => diffAberto = (alvo, escopo), janela =>
        {
            var lista = ListaDaPrevia(janela);
            ScrollViewer.GetHorizontalScrollBarVisibility(lista).Should().Be(ScrollBarVisibility.Disabled);
            VirtualizingPanel.GetIsVirtualizingWhenGrouping(lista).Should().BeTrue();
            lista.Items.Groups!.Cast<CollectionViewGroup>().Select(g => g.ItemCount).Should().Equal(1, 1);
            var textos = Visuais.Descendentes(lista).OfType<TextBlock>().ToArray();
            textos.Select(t => t.Text).Should().Contain("loja-core").And.Contain("loja-web").And.Contain("1 arquivo");

            var linha = (ListBoxItem)lista.ItemContainerGenerator.ContainerFromIndex(0);
            var controles = Visuais.Descendentes(linha).ToArray();
            var nome = controles.OfType<TextBlock>().Single(t => t.Text == "Pedido.cs");
            nome.FontWeight.Should().Be(FontWeights.SemiBold);
            var pasta = controles.OfType<TextBlock>().Single(t => t.Text == "src/pasta-com-caminho-longo/servicos");
            pasta.TextTrimming.Should().Be(TextTrimming.CharacterEllipsis);
            pasta.TextWrapping.Should().Be(TextWrapping.NoWrap);

            var acoes = Botao(janela, "Ações dos marcados");
            var marcar = Item(acoes, "Marcar arquivos novos");
            var excluir = Item(acoes, "Excluir novos…");
            var descartar = Item(acoes, "Descartar alterações…");
            acoes.IsEnabled.Should().BeTrue();
            excluir.IsEnabled.Should().BeFalse();
            marcar.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            excluir.IsEnabled.Should().BeTrue();
            descartar.IsEnabled.Should().BeFalse();

            lista.SelectedIndex = 0;
            Botao(janela, "Ver diff").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            diffAberto.Should().Be((alterado, Todos));

            Visuais.Descendentes(janela).OfType<ComboBox>().Single().SelectedItem = Staging;
            janela.UpdateLayout();
            lista.Items.Count.Should().Be(1);
            acoes.IsEnabled.Should().BeFalse();
            Visuais.Descendentes(lista).OfType<CheckBox>().Single().IsEnabled.Should().BeFalse();
            Botao(janela, "Ver diff").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            diffAberto.Should().Be((alterado, Staging));
        });
    }

    [Fact]
    public void Mostra_aviso_de_branch_abaixo_do_campo_e_dispensa_grupos_quando_ha_um_projeto()
    {
        var arquivo = new AlvoDeArquivoLocal(@"C:\projetos\loja-core", new("README.md", TipoAlteracao.Modificado));
        ComFormulario([arquivo], (_, _) => { }, janela =>
        {
            ListaDaPrevia(janela).Items.Groups.Should().BeNull();
            var campo = Visuais.Descendentes(janela).OfType<TextBox>().Single(t => AutomationProperties.GetHelpText(t) == Aviso);
            campo.ToolTip.Should().BeNull();
            var aviso = Visuais.Descendentes(janela).OfType<TextBlock>().Single(t => t.Text == Aviso);
            campo.TranslatePoint(new Point(0, campo.ActualHeight), janela).Y.Should().BeLessThan(aviso.TranslatePoint(new Point(), janela).Y);
        });
    }

    [Fact]
    public void Publicar_branch_nova_comeca_desmarcado_e_depende_do_push()
    {
        ComFormulario([], (_, _) => { }, janela =>
        {
            var caixas = Visuais.Descendentes(janela).OfType<CheckBox>().ToArray();
            var push = caixas.Single(c => Equals(c.Content, "Fazer push em seguida"));
            var publicar = caixas.Single(c => Equals(c.Content, "Publicar branch nova no origin"));
            push.IsChecked.Should().BeFalse();
            publicar.IsChecked.Should().BeFalse();
            publicar.IsEnabled.Should().BeFalse();

            push.IsChecked = true;
            publicar.IsEnabled.Should().BeTrue();
            publicar.IsChecked = true;
            push.IsChecked = false;
            publicar.IsEnabled.Should().BeFalse();
            publicar.IsChecked.Should().BeFalse();
        });
    }

    [Fact]
    public void Muitos_arquivos_rolam_so_na_lista_sem_rolagem_do_formulario_por_fora()
    {
        var arquivos = Enumerable.Range(1, 60)
            .Select(i => new AlvoDeArquivoLocal(@"C:\projetos\loja-core", new($"src/Arquivo{i}.cs", TipoAlteracao.Modificado)))
            .ToArray();
        ComFormulario(arquivos, (_, _) => { }, janela =>
        {
            janela.UpdateLayout();
            var lista = ListaDaPrevia(janela);
            var rolagens = Visuais.Descendentes(janela).OfType<ScrollViewer>()
                .Where(r => r.ComputedVerticalScrollBarVisibility == Visibility.Visible).ToArray();
            rolagens.Should().ContainSingle().Which.TemplatedParent.Should().BeSameAs(lista);
            janela.ActualHeight.Should().BeLessThanOrEqualTo(janela.MaxHeight);
            var rotulo = Visuais.Descendentes(janela).OfType<TextBlock>().First(t => t.Text == "Arquivos no commit");
            rotulo.TranslatePoint(new Point(), janela).Y.Should().BeGreaterThan(0);
        });
    }

    static ListBox ListaDaPrevia(Window janela) => Visuais.Descendentes(janela).OfType<ListBox>()
        .Single(l => AutomationProperties.GetName(l) == "Prévia dos arquivos do commit");

    static Button Botao(Window janela, string texto) => Visuais.Descendentes(janela).OfType<Button>().Single(b => Equals(b.Content, texto));

    static MenuItem Item(Button botao, string texto) => botao.ContextMenu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, texto));

    [Fact]
    public void Rodape_conta_projetos_e_arquivos_de_acordo_com_o_escopo_e_branch()
    {
        var core = new Projeto("loja-core", @"C:\loja-core");
        var web = new Projeto("loja-web", @"C:\loja-web");
        var staged = new ArquivoAlterado("staged.cs", TipoAlteracao.Modificado, CodigoStatus: "M ");
        var local = new ArquivoAlterado("local.cs", TipoAlteracao.Modificado, CodigoStatus: " M");
        PreviaDeCommit[] previa = [new(core, "main", 2, 0, false, "", [staged, local]), new(web, "", 1, 0, false, "", [staged])];
        ComFormulario([new(core.Caminho, staged), new(core.Caminho, local), new(web.Caminho, staged)], (_, _) => { },
            janela =>
            {
                janela.TotalDoCommit.Text.Should().Be("1 projeto · 2 arquivos");
                janela.ProjetosForaDoCommit.Text.Should().Contain("loja-web").And.Contain("branch");
                Visuais.Descendentes(janela).OfType<TextBox>().Single(t => AutomationProperties.GetHelpText(t) == Aviso).Text = "nova";
                janela.TotalDoCommit.Text.Should().Be("2 projetos · 3 arquivos");
                Visuais.Descendentes(janela).OfType<ComboBox>().Single().SelectedItem = Staging;
                janela.TotalDoCommit.Text.Should().Be("2 projetos · 2 arquivos");
                janela.ProjetosForaDoCommit.Visibility.Should().Be(Visibility.Collapsed);
            }, (escopo, branch) => ResumoDoCommit.De(previa, new("", SomenteStaging: escopo == Staging, NovaBranch: branch)));
    }

    static void ComFormulario(IReadOnlyList<AlvoDeArquivoLocal> arquivos, Action<AlvoDeArquivoLocal, string> diff,
        Action<JanelaDeFormulario> verificar, Func<string, string, ResumoDoCommit>? resumir = null)
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-previa-commit-");
        try
        {
            WpfDeTeste.Executar(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                var janela = servicos.GetRequiredService<JanelaDeFormulario>();
                janela.Receber(new PedidoDeFormulario("Commit", "", [
                    new CampoTexto("branch", "Criar branch nos projetos sem branch", Aviso: Aviso),
                    new CampoOpcoes("escopo", "Arquivos no commit", [Todos, Staging]),
                    .. AcoesDeCommitEPush.CamposDeEnvioDoCommit(),
                    new CampoArquivosLocais(arquivos, () => Task.FromResult(arquivos),
                        (_, alvo, escopo) => { diff(alvo, escopo); return Task.CompletedTask; },
                        new AcoesEmArquivosLocais(null!), "escopo", (alvo, escopo) => escopo != Staging || alvo.Arquivo.EstaEmStaging,
                        escopo => escopo != Staging, resumir),
                ]));
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -2000;
                janela.Show();
                try
                {
                    janela.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                    verificar(janela);
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }
}
