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
    const string Aviso = "Sem nova branch, os projetos em detached HEAD serão ignorados.";

    [Fact]
    public void Desmarcar_exclui_do_commit_e_persiste_ao_trocar_escopo()
    {
        var alvo = new AlvoDeArquivoLocal("repo", new("a.txt", TipoAlteracao.Modificado, CodigoStatus: "M "));
        IReadOnlyList<AlvoDeArquivoLocal> inclusos = [];
        ComFormulario([alvo], (_, _) => { }, janela =>
        {
            inclusos.Should().ContainSingle();
            var caixa = Visuais.Descendentes(ListaDaPrevia(janela)).OfType<CheckBox>().Single();
            caixa.IsChecked = false;
            caixa.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            inclusos.Should().BeEmpty();
            Visuais.Descendentes(janela).OfType<ComboBox>().Single().SelectedItem = Staging;
            inclusos.Should().BeEmpty();
        }, selecionar: itens => inclusos = itens);
    }

    [Fact]
    public void Nova_branch_exige_nome_e_desmarcar_descarta_o_destino()
    {
        ComFormulario([], (_, _) => { }, janela =>
        {
            var criar = Caixa(janela, "Nova branch");
            var nome = Visuais.Descendentes(janela).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Nome da nova branch");
            criar.IsChecked.Should().BeFalse();
            nome.IsEnabled.Should().BeFalse();
            criar.IsChecked = true;
            nome.IsEnabled.Should().BeTrue();
            nome.Text = "  ";
            janela.Confirmar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            janela.Resultado.Should().BeNull();
            nome.Text = "feat/pedido";
            criar.IsChecked = false;
            janela.Confirmar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((RespostaDeFormulario)janela.Resultado!).Texto("branch").Should().BeEmpty();
        });
    }

    [Fact]
    public void Agrupa_arquivos_exibe_nome_e_pasta_e_respeita_escopo_do_diff_e_das_acoes()
    {
        var alterado = new AlvoDeArquivoLocal(@"C:\projetos\loja-core",
            new("src/pasta-com-caminho-longo/servicos/Pedido.cs", TipoAlteracao.Modificado, CodigoStatus: "MM")
            {
                Linhas = new(12, 4),
                LinhasEmStaging = new(7, 2),
            });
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
            controles.OfType<TextBlock>().Select(t => t.Text).Should().Contain(["+12", "−4"]);
            var pasta = controles.OfType<TextBlock>().Single(t => t.Text == "src/pasta-com-caminho-longo/servicos");
            pasta.TextTrimming.Should().Be(TextTrimming.CharacterEllipsis);
            pasta.TextWrapping.Should().Be(TextWrapping.NoWrap);

            var acoes = Botao(janela, "Ações de arquivo");
            var marcar = Item(acoes, "Marcar arquivos novos");
            var descartar = Item(acoes, "Descartar…");
            Visuais.Descendentes(lista).OfType<CheckBox>().Should().OnlyContain(c => c.IsChecked == true);
            descartar.IsEnabled.Should().BeFalse();
            marcar.IsEnabled.Should().BeFalse();
            lista.SelectedIndex = 0;
            descartar.IsEnabled.Should().BeTrue();

            lista.SelectedIndex = 0;
            Botao(janela, "Ver diff").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            diffAberto.Should().Be((alterado, Todos));

            Visuais.Descendentes(janela).OfType<ComboBox>().Single().SelectedItem = Staging;
            janela.UpdateLayout();
            lista.Items.Count.Should().Be(1);
            Visuais.Descendentes(lista).OfType<TextBlock>().Select(t => t.Text).Should().Contain(["+7", "−2"]);
            acoes.IsEnabled.Should().BeFalse();
            Visuais.Descendentes(lista).OfType<CheckBox>().Single().IsEnabled.Should().BeTrue();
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
            campo.ToolTip.Should().NotBeNull();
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
                Caixa(janela, "Nova branch").IsChecked = true;
                Visuais.Descendentes(janela).OfType<TextBox>().Single(t => AutomationProperties.GetHelpText(t) == Aviso).Text = "nova";
                janela.TotalDoCommit.Text.Should().Be("2 projetos · 3 arquivos");
                Visuais.Descendentes(janela).OfType<ComboBox>().Single().SelectedItem = Staging;
                janela.TotalDoCommit.Text.Should().Be("2 projetos · 2 arquivos");
                janela.ProjetosForaDoCommit.Visibility.Should().Be(Visibility.Collapsed);
            }, (escopo, branch, amend) => ResumoDoCommit.De(previa, new("", SomenteStaging: escopo == Staging, NovaBranch: branch), amend));
    }

    static CampoDeFormulario[] MensagemEAmend(ModoAmend? modo, bool marcado = false, string dica = "Último commit: abc1234 · fix: antigo") =>
    [
        new CampoTexto("mensagem", "Mensagem do commit", "TKT-1 ", VariasLinhas: true, Obrigatorio: true),
        new CampoAmend("Amend do último commit", dica, modo, marcado),
    ];

    static ModoAmend Modo(bool publicado = false) => new("fix: antigo\n\ncorpo", "Amend do último commit", "Corrige o último commit", "Amend",
        publicado ? "Já no remoto" : null, publicado ? ["push", "publicar"] : null, "Use o Push com force-with-lease");

    static TextBox Mensagem(Window janela) => Visuais.Descendentes(janela).OfType<TextBox>().Single(t => t.AcceptsReturn);

    static CheckBox Caixa(Window janela, string texto) => Visuais.Descendentes(janela).OfType<CheckBox>().Single(c => Equals(c.Content, texto));

    [Fact]
    public void Amend_troca_mensagem_titulo_e_botao_e_desmarcar_volta_o_que_estava()
    {
        var core = new Projeto("loja-core", @"C:\loja-core");
        PreviaDeCommit[] previa = [new(core, "main", 0, 0, false, "", [])];
        ComFormulario([], (_, _) => { }, janela =>
        {
            var amend = Caixa(janela, "Amend do último commit");
            amend.IsEnabled.Should().BeTrue();
            Visuais.Descendentes(janela).OfType<TextBlock>().Should().Contain(t => t.Text == "Último commit: abc1234 · fix: antigo");
            janela.TotalDoCommit.Text.Should().Be("0 projetos · 0 arquivos");

            amend.IsChecked = true;
            Mensagem(janela).Text.Should().Be("fix: antigo\n\ncorpo");
            janela.Title.Should().Be("Amend do último commit");
            janela.Descricao.Text.Should().Be("Corrige o último commit");
            janela.Confirmar.Content.Should().Be("Amend");
            janela.TotalDoCommit.Text.Should().Be("Amend · só a mensagem");
            janela.ProjetosForaDoCommit.Visibility.Should().Be(Visibility.Collapsed);
            Caixa(janela, "Fazer push em seguida").IsEnabled.Should().BeTrue();

            amend.IsChecked = false;
            Mensagem(janela).Text.Should().Be("TKT-1 ");
            janela.Title.Should().Be("Commit");
            janela.Confirmar.Content.Should().Be("Criar commits");
        }, (escopo, branch, amend) => ResumoDoCommit.De(previa, new("", SomenteStaging: escopo == Staging, NovaBranch: branch), amend),
        MensagemEAmend(Modo()));
    }

    [Fact]
    public void Amend_ja_marcado_de_commit_publicado_avisa_e_bloqueia_o_push()
    {
        ComFormulario([], (_, _) => { }, janela =>
        {
            Caixa(janela, "Amend do último commit").IsChecked.Should().BeTrue();
            Caixa(janela, "Nova branch").IsEnabled.Should().BeFalse();
            Mensagem(janela).Text.Should().Be("fix: antigo\n\ncorpo");
            Visuais.Descendentes(janela).OfType<TextBlock>().Single(t => t.Text == "Já no remoto").Visibility.Should().Be(Visibility.Visible);
            var push = Caixa(janela, "Fazer push em seguida");
            push.IsEnabled.Should().BeFalse();
            push.ToolTip.Should().Be("Use o Push com force-with-lease");
            Caixa(janela, "Publicar branch nova no origin").IsEnabled.Should().BeFalse();

            Caixa(janela, "Amend do último commit").IsChecked = false;
            push.IsEnabled.Should().BeTrue();
            Mensagem(janela).Text.Should().Be("TKT-1 ");
            Visuais.Descendentes(janela).OfType<TextBlock>().Single(t => t.Text == "Já no remoto").Visibility.Should().Be(Visibility.Collapsed);
        }, antes: MensagemEAmend(Modo(publicado: true), marcado: true));
    }

    [Fact]
    public void Amend_com_varios_projetos_fica_desabilitado_com_a_dica()
    {
        const string Dica = "O amend corrige um projeto por vez.";
        ComFormulario([], (_, _) => { }, janela =>
        {
            var amend = Caixa(janela, "Amend do último commit");
            amend.IsEnabled.Should().BeFalse();
            AutomationProperties.GetHelpText(amend).Should().Be(Dica);
            Visuais.Descendentes(janela).OfType<TextBlock>().Should().Contain(t => t.Text == Dica);
        }, antes: MensagemEAmend(null, dica: Dica));
    }

    [Fact]
    public void Campo_do_amend_desabilita_sem_um_unico_projeto_e_bloqueia_push_quando_publicado()
    {
        AcoesDeCommitEPush.CampoDoAmend(null, false).Modo.Should().BeNull();
        AcoesDeCommitEPush.CampoDoAmend(GitStation.Core.Resultado.Falha<PreviaDeAmend>("Sem branch"), false).Dica.Should().Be("Sem branch");
        var projeto = new Projeto("loja-core", @"C:\loja-core");
        var publicado = AcoesDeCommitEPush.CampoDoAmend(GitStation.Core.Resultado.Ok(
            new PreviaDeAmend(projeto, "main", "abcdef1234567", "fix: antigo\n\ncorpo", "", ["origin/main"])), true);
        publicado.Valor.Should().BeTrue();
        publicado.Dica.Should().Be("Último commit: abcdef1 · fix: antigo");
        publicado.Modo!.CaixasBloqueadas.Should().Equal("push", "publicar");
        publicado.Modo.Aviso.Should().Contain("force-with-lease");
        publicado.Modo.Confirmar.Should().Be("Amend");
    }

    static void ComFormulario(IReadOnlyList<AlvoDeArquivoLocal> arquivos, Action<AlvoDeArquivoLocal, string> diff,
        Action<JanelaDeFormulario> verificar, Func<string, string, bool, ResumoDoCommit>? resumir = null, IReadOnlyList<CampoDeFormulario>? antes = null,
        Action<IReadOnlyList<AlvoDeArquivoLocal>>? selecionar = null)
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
                    .. antes ?? [],
                    AcoesDeCommitEPush.CampoDaBranch(true),
                    new CampoOpcoes("escopo", "Arquivos no commit", [Todos, Staging]),
                    .. AcoesDeCommitEPush.CamposDeEnvioDoCommit(),
                    new CampoArquivosLocais(arquivos, () => Task.FromResult(arquivos),
                        (_, alvo, escopo) => { diff(alvo, escopo); return Task.CompletedTask; },
                        new AcoesEmArquivosLocais(null!), "escopo", (alvo, escopo) => escopo != Staging || alvo.Arquivo.EstaEmStaging,
                        escopo => escopo != Staging, resumir, selecionar),
                ], "Criar commits"));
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
