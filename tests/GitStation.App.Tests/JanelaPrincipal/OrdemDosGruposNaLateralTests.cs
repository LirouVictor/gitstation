using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>
/// Ordem dos grupos pela lateral: o menu do botão direito (Mover para cima/baixo, apagado nas pontas) e o destino do arraste, com a
/// ordem gravada no catálogo e seguida pela grade agrupada e por Configurações. "Sem grupo" e "Todos os projetos" ficam fixos.
/// O arraste em si (DoDragDrop) não dá para simular: o teste confere o destino que a linha de inserção mostra e o que o soltar faz.
/// </summary>
public sealed class OrdemDosGruposNaLateralTests
{
    [Fact]
    public void Menu_e_arraste_mudam_a_ordem_na_lateral_na_grade_e_em_configuracoes()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-ordem-grupos-");
        try
        {
            var raiz = Path.Combine(dados.FullName, "projetos");
            foreach (var pasta in new[] { "web-a", "app-a", "core-a", "avulso" })
                Directory.CreateDirectory(Path.Combine(raiz, pasta, ".git"));
            var pastaDeDados = new PastaDeDados(dados.FullName);
            new Armazenamento<CatalogoDeProjetos>(pastaDeDados, "projetos").Salvar(new CatalogoDeProjetos
            {
                Raiz = raiz,
                Grupos =
                [
                    new GrupoDeProjetos("web", "Web") { Padroes = ["web-*"] },
                    new GrupoDeProjetos("vazio", "Vazio") { Padroes = ["nada-*"] },
                    new GrupoDeProjetos("app", "App") { Padroes = ["app-*"] },
                    new GrupoDeProjetos("core", "Core") { Padroes = ["core-*"] },
                ],
            }).EhOk.Should().BeTrue();
            new Armazenamento<PreferenciasDeAparencia>(pastaDeDados, PreferenciasDeAparencia.Nome)
                .Salvar(new PreferenciasDeAparencia { AgruparProjetosPorGrupo = true }).EhOk.Should().BeTrue();

            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), pastaDeDados);
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    Task Ocioso() => janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
                    var modelo = (JanelaPrincipalViewModel)janela.DataContext;
                    var lateral = modelo.BarraLateral;
                    var configuracao = servicos.GetRequiredService<IConfiguracaoDeProjetos>();
                    ItemDeGrupo Grupo(string id) => lateral.Grupos.Single(g => g.Id == id);
                    string[] Lateral() => [.. lateral.Grupos.Select(g => g.Id)];
                    string[] Catalogo() => [.. configuracao.Catalogo.Grupos.Select(g => g.Id)];
                    string[] Grade() => [.. janela.Grade.Items.Groups!.Cast<CollectionViewGroup>().Select(g => ((GrupoDaGrade)g.Name).Id)];
                    await Ocioso();

                    Lateral().Should().Equal("web", "app", "core", GruposEspeciais.SemGrupo, GruposEspeciais.Todos);
                    Grade().Should().Equal("web", "app", "core", GruposEspeciais.SemGrupo);
                    Grupo("web").Dica.Should().Contain("Arraste para mudar a ordem");
                    Grupo(GruposEspeciais.Todos).Dica.Should().NotContain("Arraste");

                    // Menu: nas pontas a opção fica apagada com o motivo.
                    var primeiro = janela.MenuDoGrupo(Grupo("web")).Items.OfType<MenuItem>().ToList();
                    (primeiro[0].IsEnabled, primeiro[0].ToolTip, primeiro[1].IsEnabled).Should().Be((false, "Já é o primeiro grupo", true));
                    var ultimo = janela.MenuDoGrupo(Grupo("core")).Items.OfType<MenuItem>().ToList();
                    (ultimo[0].IsEnabled, ultimo[1].IsEnabled, ultimo[1].ToolTip).Should().Be((true, false, "Já é o último grupo"));
                    BarraLateralViewModel.Movel(Grupo(GruposEspeciais.SemGrupo)).Should().BeFalse();
                    BarraLateralViewModel.Movel(Grupo(GruposEspeciais.Todos)).Should().BeFalse();

                    // Mover para baixo: o grupo sem projeto (oculto na lateral) não atrapalha a posição.
                    primeiro[1].Command.Execute(null);
                    await Ocioso();
                    Lateral().Should().Equal("app", "web", "core", GruposEspeciais.SemGrupo, GruposEspeciais.Todos);
                    Catalogo().Should().Equal("vazio", "app", "web", "core");
                    Grade().Should().Equal("app", "web", "core", GruposEspeciais.SemGrupo);
                    new ConfiguracaoDeProjetos(pastaDeDados).Catalogo.Grupos.Select(g => g.Id).Should().Equal("vazio", "app", "web", "core");

                    // Arraste: o destino vem da metade do grupo sob o ponteiro; nada nos grupos fixos nem onde ele já está.
                    await Ocioso();
                    Point Ponto(string id, double fracao)
                    {
                        var linha = Visuais.Descendentes(janela.ListaDeGrupos).OfType<ItemClicavel>().Single(i => ((ItemDeGrupo)i.DataContext).Id == id);
                        return linha.TranslatePoint(new Point(linha.ActualWidth / 2, linha.ActualHeight * fracao), janela.ListaDeGrupos);
                    }
                    var core = Grupo("core");
                    janela.DestinoDoGrupo(core, Ponto("app", 0.25)).Should().Match<(ItemDeGrupo Alvo, bool Depois, double Y)?>(d => d!.Value.Alvo.Id == "app" && !d.Value.Depois);
                    janela.DestinoDoGrupo(core, Ponto("web", 0.75)).Should().BeNull("logo depois do vizinho de cima é onde ele já está");
                    janela.DestinoDoGrupo(core, Ponto(GruposEspeciais.Todos, 0.25)).Should().BeNull();
                    janela.DestinoDoGrupo(core, Ponto(GruposEspeciais.SemGrupo, 0.75)).Should().BeNull();
                    var destino = janela.DestinoDoGrupo(core, Ponto("app", 0.25))!.Value;
                    lateral.MoverGrupo(core, destino.Alvo, destino.Depois).Should().BeTrue();
                    await Ocioso();
                    Lateral().Should().Equal("core", "app", "web", GruposEspeciais.SemGrupo, GruposEspeciais.Todos);
                    Grade().Should().Equal("core", "app", "web", GruposEspeciais.SemGrupo);

                    // Configurações > Grupos segue a mesma ordem (antes, por nome).
                    var painel = servicos.GetRequiredService<PainelDeGrupos>();
                    painel.Atualizar();
                    ((IEnumerable<GrupoDeProjetos>)painel.Grupos.ItemsSource).Select(g => g.Id).Should().Equal("vazio", "core", "app", "web");
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally
        {
            for (var tentativa = 0; ; tentativa++)
            {
                try { dados.Delete(recursive: true); break; }
                catch (IOException) when (tentativa < 40) { Thread.Sleep(100); }
            }
        }
    }
}
