using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Comandos;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>Opção Busca única: desligada, a tela de sempre; ligada, um campo só no topo que filtra a grade e lista os comandos.</summary>
public sealed class BuscaUnicaTests
{
    [Fact]
    public void Desligada_mantem_a_paleta_e_a_busca_de_projeto_e_ligada_junta_as_duas_no_topo()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-unica-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    await VerificarAsync(janela, servicos);
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }

    static async Task VerificarAsync(Modulos.JanelaPrincipal.JanelaPrincipal janela, IServiceProvider servicos)
    {
        var catalogo = servicos.GetRequiredService<ICatalogoDeComandos>();
        var modelo = (JanelaPrincipalViewModel)janela.DataContext;
        var paleta = janela.Paleta!;
        Task Comando(string id) => catalogo.Todos.Single(c => c.Id == id).ExecutarAsync();
        Task Ocioso() => janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
        object? Focado() => FocusManager.GetFocusedElement(janela);
        void Tecla(Key tecla) => janela.BuscaUnica.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(janela.BuscaUnica)!, 0, tecla)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
        await Ocioso();

        // Desligada (padrão): tudo como antes.
        janela.BuscaUnica.Visibility.Should().Be(Visibility.Collapsed);
        (janela.CampoDeComandos.Visibility, janela.CampoDeBusca.Visibility).Should().Be((Visibility.Visible, Visibility.Visible));
        (janela.BotaoAtualizarStatus.Visibility, janela.FaixaDaBuscaUnica.Visibility).Should().Be((Visibility.Visible, Visibility.Collapsed));
        janela.BotaoAtualizarStatus.Content.Should().NotBeNull();
        await Comando("janela.buscar-projetos");
        Focado().Should().BeSameAs(janela.CampoDeBusca, "Ctrl+F foca a busca de projeto");
        // A busca de projeto também espera a pausa da digitação, mas Enter aplica na hora.
        janela.CampoDeBusca.Text = "zzz";
        modelo.Grade.Busca.Should().BeEmpty();
        janela.CampoDeBusca.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(janela.CampoDeBusca)!, 0, Key.Enter)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
        modelo.Grade.Busca.Should().Be("zzz");
        modelo.Grade.LimparBusca();
        await Ocioso();
        janela.AbrirPaleta();
        (paleta.Aberta, paleta.SoLista).Should().Be((true, false), "Ctrl+K abre a paleta de sempre");
        paleta.Fechar();
        await Task.Delay(300);

        servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with { BuscaUnica = true });
        await Ocioso();

        janela.BuscaUnica.Visibility.Should().Be(Visibility.Visible);
        (janela.CampoDeComandos.Visibility, janela.CampoDeBusca.Visibility).Should().Be((Visibility.Collapsed, Visibility.Collapsed));
        janela.BotaoAtualizarStatus.Visibility.Should().Be(Visibility.Collapsed, "Atualizar status sai do cabeçalho da grade");
        janela.AtualizarNaBuscaUnica.IsVisible.Should().BeTrue("e vem para o lado da busca única");
        janela.AtualizarNaBuscaUnica.Content.Should().BeNull("só com o ícone");
        janela.AtualizarNaBuscaUnica.ToolTip.Should().Be("Atualizar status (F5)");
        janela.Cabecalho.Visibility.Should().Be(Visibility.Visible, "sem a barra flutuante, a linha do título fica");
        janela.FaixaDeComandos.Margin.Top.Should().BeGreaterThan(2, "a barra não fica colada no topo");

        await Comando("janela.buscar-projetos");
        Focado().Should().BeSameAs(janela.BuscaUnica, "Ctrl+F foca a busca única");
        janela.AbrirPaleta();
        Focado().Should().BeSameAs(janela.BuscaUnica, "Ctrl+K também");
        (paleta.Aberta, paleta.SoLista).Should().Be((true, true), "abre só a lista, embaixo da busca");
        var lista = (PaletaDeComandosViewModel)paleta.DataContext;
        lista.Itens.Should().HaveCount(BuscaDeComandos.Filtrar(catalogo.Todos, "").Count);
        lista.Selecionado.Should().BeNull("com a busca vazia, Enter não executa nada sozinho");

        // Digitar filtra a grade numa pausa da digitação (uma vez por rajada); sem comando que bata, a lista fecha na hora.
        var filtragens = 0;
        modelo.Grade.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(GradeDeProjetosViewModel.Busca)) filtragens++; };
        foreach (var tecla in new[] { "z", "zz", "zzz", "zzz-", "zzz-projeto" }) janela.BuscaUnica.Text = tecla;
        paleta.Aberta.Should().BeFalse("a lista de comandos não espera a pausa");
        (modelo.Grade.Busca, filtragens).Should().Be(("", 0), "a grade ainda não filtrou");
        await Task.Delay(400);
        await Ocioso();
        filtragens.Should().Be(1, "uma filtragem por rajada de teclas");
        modelo.Grade.Busca.Should().Be("zzz-projeto");
        modelo.Grade.TituloVazio.Should().Contain("zzz-projeto", "a grade mostra a busca sem resultados");
        paleta.Aberta.Should().BeFalse();

        // O nome de um comando: a lista abre com ele escolhido e Enter executa e limpa a busca.
        var saida = catalogo.Todos.Single(c => c.Id == "janela.saida");
        var recolhida = modelo.Saida.Recolhida;
        janela.BuscaUnica.Text = saida.Texto;
        await Ocioso();
        (paleta.Aberta, paleta.SoLista).Should().Be((true, true));
        lista.Selecionado!.Comando.Id.Should().Be("janela.saida");
        Tecla(Key.Enter);
        await Ocioso();
        modelo.Saida.Recolhida.Should().Be(!recolhida, "Enter executou o comando");
        modelo.Grade.Busca.Should().BeEmpty();

        // Esc fecha a lista e limpa a busca.
        janela.BuscaUnica.Text = saida.Texto;
        await Ocioso();
        paleta.Aberta.Should().BeTrue();
        Tecla(Key.Escape);
        await Task.Delay(300);
        paleta.Aberta.Should().BeFalse();
        modelo.Grade.Busca.Should().BeEmpty();

        // Com a barra flutuante, a linha do título ficaria só com "Projetos": some, e a grade desce 12 px da busca. O espaço medido
        // para a grade e a Saída leva a mesma margem, senão a Saída passa por baixo da barra de status.
        servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with { BarraDeAcoesFlutuante = true });
        await Ocioso();
        janela.Cabecalho.Visibility.Should().Be(Visibility.Collapsed);
        (janela.AreaDeGrade.Margin.Top, janela.EspacoDaGrade.Margin.Top).Should().Be((12, 12));
        servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with { BarraDeAcoesFlutuante = false });
        await Ocioso();
        janela.Cabecalho.Visibility.Should().Be(Visibility.Visible);
        (janela.AreaDeGrade.Margin.Top, janela.EspacoDaGrade.Margin.Top).Should().Be((0, 0));

        servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with { BuscaUnica = false });
        await Ocioso();
        (janela.BuscaUnica.Visibility, janela.CampoDeBusca.Visibility).Should().Be((Visibility.Collapsed, Visibility.Visible));
        (janela.BotaoAtualizarStatus.Visibility, janela.AtualizarNaBuscaUnica.IsVisible).Should().Be((Visibility.Visible, false));
        janela.BotaoAtualizarStatus.Content.Should().NotBeNull();
    }
}
