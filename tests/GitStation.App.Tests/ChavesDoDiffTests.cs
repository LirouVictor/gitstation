using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class ChavesDoDiffTests
{
    [Fact]
    public void Chaves_redesenham_o_diff_em_todas_as_trocas_e_nao_so_na_primeira() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        var recolhido = painel.Vista!.Dir.Count;

        foreach (var _ in Enumerable.Range(0, 3))
        {
            Alternar(painel.ChaveRecolher);
            painel.Vista!.Dir.Count.Should().Be(80, "desligada, a chave mostra todas as linhas");
            Alternar(painel.ChaveRecolher);
            painel.Vista!.Dir.Count.Should().Be(recolhido);
        }

        painel.Vista!.Blocos.Should().HaveCount(1, "a linha que só mudou espaços conta como igual");
        Alternar(painel.ChaveIgnorar);
        painel.Vista!.Blocos.Should().HaveCount(2);
        Alternar(painel.ChaveIgnorar);
        painel.Vista!.Blocos.Should().HaveCount(1);
        janela.Close();
    });

    [Fact]
    public void Definir_as_chaves_por_codigo_desenha_uma_vez_com_os_dois_valores() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();

        painel.DefinirChaves(recolher: false, ignorar: false);

        painel.Vista!.Dir.Count.Should().Be(80);
        painel.Vista!.Blocos.Should().HaveCount(2);
        janela.Close();
    });

    [Fact]
    public void Reabrir_restaura_as_chaves_do_disco() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var pasta = System.IO.Directory.CreateTempSubdirectory();
        try
        {
            PainelDiff Criar()
            {
                var painel = new PainelDiff();
                painel.LigarPreferencias(new(new GitStation.Core.Armazenamento.Armazenamento<GitStation.App.Modulos.JanelaPrincipal.PreferenciasDaJanela>(
                    new(pasta.FullName), "janela")));
                return painel;
            }
            var primeiro = Criar();
            primeiro.ChaveIgnorar.IsChecked.Should().BeTrue();
            primeiro.ChaveRecolher.IsChecked = false;
            primeiro.ChaveIgnorar.IsChecked = false;
            var segundo = Criar();
            segundo.ChaveRecolher.IsChecked.Should().BeFalse();
            segundo.ChaveIgnorar.IsChecked.Should().BeFalse();
        }
        finally { pasta.Delete(true); }
    });

    [Fact]
    public void Filtros_independentes_em_linhas_vizinhas() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\r\nb \nc \r\n"), ArquivoTexto.DeTexto("a\nb\nc\n"));
        painel.Mostrar(new("x.txt", TipoAlteracao.Modificado), modelo);
        painel.ChaveFim.IsChecked = false;
        painel.Vista!.Adicionadas.Should().Be(2);
        painel.ChaveFim.IsChecked = true;
        painel.ChaveIgnorar.IsChecked = false;
        painel.Vista!.Adicionadas.Should().Be(2);
        janela.Close();
    });

    [Fact]
    public void Busca_revela_linha_recolhida_e_seleciona_texto_original() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        painel.AbrirBusca(false);
        painel.CampoBusca.Text = "linha 40";
        painel.ExecutarBusca();
        painel.Direito.Editor.SelectedText.Should().Be("linha 40");
        painel.AbrirBusca(true);
        painel.CampoBusca.Text = "5";
        painel.ExecutarBusca();
        painel.Vista!.Dir[painel.Direito.Editor.TextArea.Caret.Line - 1].Numero.Should().Be(5);
        janela.Close();
    });

    [Fact]
    public void Ignorar_com_recolhimento_desligado_preserva_o_documento() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        painel.ChaveRecolher.IsChecked = false;
        var versao = painel.Direito.Editor.Document.Version;
        painel.ChaveIgnorar.IsChecked = false;
        painel.Direito.Editor.Document.Version.Should().BeSameAs(versao);
        janela.Close();
    });

    [Fact]
    public void Coluna_unica_mostra_remocao_e_adicao_em_sequencia() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        painel.Unificado.IsChecked = true;
        painel.EditorUnificado.Text.Should().Contain("- linha 61\n+ linha 61 mudou");
        painel.Unificado.IsChecked = false;
        painel.Grade.IsVisible.Should().BeTrue();
        janela.Close();
    });

    [Fact]
    public void Navegar_arquivos_respeita_as_extremidades() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var lista = new ListaArquivos();
        lista.Definir([new("a", TipoAlteracao.Modificado), new("b", TipoAlteracao.Modificado)]);
        lista.NavegarArquivo(1);
        lista.NavegarArquivo(1);
        lista.Selecionado!.Caminho.Should().Be("b");
        lista.NavegarArquivo(-1);
        lista.Selecionado!.Caminho.Should().Be("a");
    });

    [Fact]
    public void Quebra_alinha_os_dois_lados_na_mesma_linha_rolavel() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        painel.Quebrar.IsChecked = true;
        painel.Quebrado.IsVisible.Should().BeTrue();
        painel.Quebrado.Items.Count.Should().Be(painel.Vista!.Dir.Count);
        painel.Unificado.IsChecked = true;
        painel.EditorUnificado.WordWrap.Should().BeTrue();
        painel.AbrirBusca(false);
        painel.CampoBusca.Text = "linha 40";
        painel.ExecutarBusca();
        painel.EditorUnificado.SelectedText.Should().Be("linha 40");
        janela.Close();
    });

    [Fact]
    public void Painel_sem_layout_aceita_mudanca_e_nao_reexibe_arquivo_anterior() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var painel = new PainelDiff();
        painel.Mostrar(new("x", TipoAlteracao.Modificado), new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a"), ArquivoTexto.DeTexto("b")));
        painel.SemDiff("Lista vazia");
        painel.ChaveIgnorar.IsChecked = false;
        painel.Vista.Should().BeNull();
        painel.Grade.Visibility.Should().Be(Visibility.Hidden);
    });

    [Fact]
    public void Acao_por_linhas_considera_a_ultima_selecao_e_a_limpa_ao_trocar_arquivo() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        painel.EditorDir.Select(0, 2);
        painel.EditorEsq.Select(3, 2);
        painel.EditorDir.SelectionLength.Should().Be(0);
        painel.EditorEsq.SelectionLength.Should().Be(2);
        painel.Mostrar(new("outro.txt", TipoAlteracao.Modificado), painel.Modelo!);
        painel.EditorEsq.SelectionLength.Should().Be(0);
        janela.Close();
    });

    [Fact]
    public void Busca_unificada_percorre_remocao_e_adicao_na_ordem_da_tela() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var (painel, janela) = Abrir();
        painel.Unificado.IsChecked = true;
        painel.AbrirBusca(false);
        painel.CampoBusca.Text = "linha 61";
        painel.ExecutarBusca();
        var editor = painel.EditorUnificado;
        editor.Document.GetText(editor.SelectionStart - 2, 2).Should().Be("- ");
        painel.ExecutarBusca();
        editor.Document.GetText(editor.SelectionStart - 2, 2).Should().Be("+ ");
        janela.Close();
    });

    // Pelo padrão de automação, como faz um leitor de tela: não há Click, só a troca de IsChecked.
    static void Alternar(System.Windows.Controls.Primitives.ToggleButton chave) =>
        ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(chave).GetPattern(PatternInterface.Toggle)).Toggle();

    static (PainelDiff Painel, Window Janela) Abrir()
    {
        var esquerda = Enumerable.Range(1, 80).Select(i => $"linha {i}").ToList();
        var direita = esquerda.ToList();
        direita[20] = "linha 21  ";
        direita[60] = "linha 61 mudou";
        var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(string.Join('\n', esquerda)), ArquivoTexto.DeTexto(string.Join('\n', direita)));
        var painel = new PainelDiff();
        var janela = new Window { Content = painel, Width = 900, Height = 500, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -3000 };
        janela.Show();
        painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo);
        return (painel, janela);
    }
}
