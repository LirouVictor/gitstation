using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;

namespace GitStation.App.Tests;

public sealed class ServicoDeTemaTests : IDisposable
{
    readonly string _pasta = Path.Combine(Path.GetTempPath(), "mgt" + Guid.NewGuid().ToString("N")[..6]);
    readonly AplicadorFalso _aplicador = new();
    readonly WeakReferenceMessenger _mensageiro = new();

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    [Fact]
    public void Cabecalho_da_grade_aberta_acompanha_o_tema_e_independe_do_destaque()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var catalogo = new CatalogoDeTemas();
            var padrao = catalogo.BuscarOuPadrao("escuro");
            var claro = catalogo.BuscarOuPadrao("claro");
            var grade = new GitStation.App.Controles.GradePadrao();
            grade.Style = (Style)Application.Current.FindResource(grade.GetType());
            var cabecalho = new DataGridColumnHeader { Style = grade.ColumnHeaderStyle };
            var janela = new Window { Content = cabecalho, ShowInTaskbar = false, ShowActivated = false };
            cabecalho.Resources.MergedDictionaries.Add(DicionarioDoTema.Montar(padrao));
            janela.Show();
            try
            {
                var neutroDoEscuro = DicionarioDoTema.FundoDoCabecalho(padrao);
                ((SolidColorBrush)cabecalho.Background).Color.Should().Be(neutroDoEscuro);
                var comOutroDestaque = new AjusteDeDestaque { Cor = Colors.Cyan }.Ajustar(padrao);
                cabecalho.Resources.MergedDictionaries[0] = DicionarioDoTema.Montar(comOutroDestaque);
                ((SolidColorBrush)cabecalho.Background).Color.Should().Be(neutroDoEscuro);
                cabecalho.Resources.MergedDictionaries[0] = DicionarioDoTema.Montar(claro);
                ((SolidColorBrush)cabecalho.Background).Color.Should().Be(DicionarioDoTema.FundoDoCabecalho(claro))
                    .And.NotBe(neutroDoEscuro);
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Sem_arquivo_abre_no_escuro_sem_animar()
    {
        var servico = Criar();
        servico.Iniciar();

        servico.Atual.Id.Should().Be("escuro");
        _aplicador.Chamadas.Should().ContainSingle().Which.Should().Be(("escuro", false));
    }

    [Fact]
    public void Tema_salvo_volta_na_proxima_abertura()
    {
        var primeiro = Criar();
        primeiro.Iniciar();
        primeiro.Trocar("ameixa-claro");

        var segundo = Criar();
        segundo.Iniciar();
        segundo.Atual.Id.Should().Be("ameixa-claro");
    }

    [Fact]
    public void Tema_salvo_no_Nacional_removido_abre_no_Amarelo_do_mesmo_lado()
    {
        Armazenamento().Salvar(new PreferenciasDeTema("verde-amarelo-claro"));

        var servico = Criar();
        servico.Iniciar();
        servico.Atual.Id.Should().Be("amarelo-claro");
        servico.AlternarPar();
        servico.Atual.Id.Should().Be("amarelo-escuro");
    }

    [Fact]
    public void Ctrl_T_vai_e_volta_no_par_do_tema_atual()
    {
        var servico = Criar();
        servico.Iniciar();
        servico.Trocar("grafite-escuro");

        servico.AlternarPar();
        servico.Atual.Id.Should().Be("grafite-claro");
        servico.AlternarPar();
        servico.Atual.Id.Should().Be("grafite-escuro");
    }

    [Fact]
    public void Id_desconhecido_nao_muda_nada_nem_grava()
    {
        var servico = Criar();
        servico.Iniciar();
        servico.Trocar("nao-existe");

        servico.Atual.Id.Should().Be("escuro");
        File.Exists(Path.Combine(_pasta, "tema.json")).Should().BeFalse();
    }

    [Fact]
    public void Trocar_avisa_quem_escuta()
    {
        DefinicaoDeTema? recebido = null;
        var ouvinte = new object();
        _mensageiro.Register<TemaMudou>(ouvinte, (_, m) => recebido = m.Tema);
        var servico = Criar();
        servico.Iniciar();

        servico.Trocar("azul-claro");
        recebido!.Id.Should().Be("azul-claro");
    }

    ServicoDeTema Criar() => new(new CatalogoDeTemas(), Armazenamento(), _aplicador, _mensageiro);

    Armazenamento<PreferenciasDeTema> Armazenamento() =>
        new(new PastaDeDados(_pasta), "tema", padrao: () => new PreferenciasDeTema("escuro"));

    sealed class AplicadorFalso : IAplicadorDeTema
    {
        public List<(string Id, bool Animar)> Chamadas { get; } = [];

        public void Aplicar(DefinicaoDeTema tema, bool animar) => Chamadas.Add((tema.Id, animar));
    }
}
