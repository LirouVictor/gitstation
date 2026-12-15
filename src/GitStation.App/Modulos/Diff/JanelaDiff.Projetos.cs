using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Diff;

public partial class JanelaDiff
{
    readonly Dictionary<string, string> _arquivosPorProjeto = new(StringComparer.OrdinalIgnoreCase);
    bool _diffDosMarcados;

    async void AoTrocarProjeto(object sender, SelectionChangedEventArgs e)
    {
        if (AbasDosProjetos.SelectedItem is not Projeto projeto || _repo == projeto.Caminho) return;
        // A edição é do arquivo do projeto que está saindo: grava ou descarta antes, ou a aba volta.
        if (!await ResolverEdicaoAsync())
        {
            AbasDosProjetos.SelectedItem = (AbasDosProjetos.ItemsSource as IEnumerable<Projeto>)?
                .FirstOrDefault(p => string.Equals(p.Caminho, _repo, StringComparison.OrdinalIgnoreCase));
            return;
        }

        if (Lista.Selecionado is { } arquivo) _arquivosPorProjeto[_repo] = arquivo.Caminho;
        _repo = projeto.Caminho;
        Monaco.Configurar(_servico, _repo);
        Lista.Definir([]);
        AtualizarAcoesMarcadas();
        MostrarMensagem(Textos.Ler("DiffCarregandoAlteracoes"));
        AbasDosProjetos.ScrollIntoView(projeto);
        await RecarregarAsync(_arquivosPorProjeto.GetValueOrDefault(_repo));
    }

    public sealed partial class Fabrica
    {
        public void AbrirDosProjetosMarcados(IReadOnlyList<Projeto> projetos, Window? dona)
        {
            var janela = CriarDosProjetosMarcados(projetos);
            ServicoDeJanelas.CentralizarNaDona(janela, dona);
            janela.Show();
        }

        internal JanelaDiff CriarDosProjetosMarcados(IReadOnlyList<Projeto> projetos)
        {
            // As mesmas ações da janela de um projeto (marcar, Descartar…, editar), sempre no projeto da aba aberta.
            var janela = Ligar(new(servico, projetos[0].Caminho) { _diffDosMarcados = true });
            janela.Title = janela.Barra.Title = Textos.Ler("DiffDosMarcados");
            janela.AbasDosProjetos.ItemsSource = projetos;
            janela.AbasDosProjetos.SelectedIndex = 0;
            janela.AbasDosProjetos.Visibility = Visibility.Visible;
            janela.MostrarMensagem(Textos.Ler("DiffCarregandoAlteracoes"));
            return janela;
        }
    }
}
