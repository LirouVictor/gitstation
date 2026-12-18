using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Modulos.Diff;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.OperacoesLote.Formulario;

public partial class JanelaDeFormulario
{
    sealed record GrupoDeArquivos(string Caminho)
    {
        public string Nome => Path.GetFileName(Path.TrimEndingDirectorySeparator(Caminho));
    }

    sealed class LinhaDeArquivo(AlvoDeArquivoLocal alvo, bool somenteStaging) : ObservableObject
    {
        bool _marcado;
        public AlvoDeArquivoLocal Alvo { get; } = alvo;
        public GitStation.Core.Diff.ContagemDeLinhas? Linhas => somenteStaging ? Alvo.Arquivo.LinhasEmStaging : Alvo.Arquivo.Linhas;
        public GrupoDeArquivos Grupo { get; } = new(alvo.Repositorio);
        public string Pasta => Alvo.Arquivo.Pasta is { Length: > 0 } pasta ? pasta : Textos.Ler("FormRaizDoRepositorio");
        public bool Marcado { get => _marcado; set => SetProperty(ref _marcado, value); }
    }

    void AdicionarArquivosLocais(CampoArquivosLocais campo)
    {
        var instrucao = Rotulo("");
        instrucao.Margin = new Thickness(0, 0, 0, 6);
        var seletor = _opcoes.Find(o => o.Campo.Chave == campo.ChaveDoEscopo).Combo;
        string Escopo() => seletor.SelectedItem as string ?? "";
        var arquivos = campo.Arquivos;
        var lista = CriarListaDaPrevia();
        var barra = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };

        var diff = new Button { Content = Textos.Ler("InterfaceVerDiff"), Margin = new Thickness(0, 0, 6, 0) };
        var acoes = new Wpf.Ui.Controls.Button
        {
            Content = Textos.Ler("FormAcoesDosMarcados"),
            Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.ChevronDown16 },
        };
        var marcarNovos = new Wpf.Ui.Controls.MenuItem { Header = Textos.Ler("FormMarcarNovos") };
        var descartar = new Wpf.Ui.Controls.MenuItem { Header = Textos.Ler("DiffDescartar"), ToolTip = Textos.Ler("DiffDescartarDica") };
        var menu = new ContextMenu { PlacementTarget = acoes, Placement = PlacementMode.Bottom,
            Items = { marcarNovos, new Separator(), descartar } };
        acoes.ContextMenu = menu;
        acoes.Click += (_, _) => menu.IsOpen = true;
        barra.Children.Add(diff);
        barra.Children.Add(acoes);
        var excluidos = new HashSet<(string Repo, string Caminho)>();
        var linhas = new List<LinhaDeArquivo>();
        var branch = _textos.Find(c => c.Campo.Chave == "branch").Caixa;
        void AtualizarResumo()
        {
            campo.Selecionar?.Invoke([.. linhas.Where(l => l.Marcado).Select(l => l.Alvo)]);
            if (campo.Resumir is { } resumir) ExibirResumoDoCommit(resumir(Escopo(), branch?.Text ?? "", AmendMarcado));
        }
        if (branch is not null) branch.TextChanged += (_, _) => AtualizarResumo();
        AmendAlterado += AtualizarResumo;

        void AtualizarBotoes()
        {
            diff.IsEnabled = lista.SelectedItem is LinhaDeArquivo;
            var podeAlterar = campo.PermiteAlterar(Escopo());
            marcarNovos.IsEnabled = podeAlterar && linhas.Any(l => AcoesEmArquivosLocais.EhNovo(l.Alvo.Arquivo) && !l.Marcado);
            descartar.IsEnabled = podeAlterar && lista.SelectedItem is LinhaDeArquivo;
            acoes.IsEnabled = marcarNovos.IsEnabled || descartar.IsEnabled;
        }

        void Exibir()
        {
            foreach (var linha in linhas)
            {
                var chave = (linha.Alvo.Repositorio, linha.Alvo.Arquivo.Caminho);
                if (linha.Marcado) excluidos.Remove(chave);
                else excluidos.Add(chave);
            }
            var selecionado = (lista.SelectedItem as LinhaDeArquivo)?.Alvo;
            var escopo = Escopo();
            var podeAlterar = campo.PermiteAlterar(escopo);
            linhas = arquivos.Where(a => campo.Inclui(a, escopo))
                .Select(a => new LinhaDeArquivo(a, escopo == Textos.Ler("DiffSomenteStaging")) { Marcado = !excluidos.Contains((a.Repositorio, a.Arquivo.Caminho)) }).ToList();
            var visao = new ListCollectionView(linhas);
            if (arquivos.Select(a => a.Repositorio).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any())
                visao.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LinhaDeArquivo.Grupo)));
            lista.ItemsSource = visao;
            lista.SelectedItem = linhas.Find(l => l.Alvo == selecionado);
            instrucao.Text = linhas.Count == 0 ? Textos.Ler("FormNenhumArquivo")
                : podeAlterar ? Textos.Ler("FormEscopoDefine")
                : Textos.Ler("FormUsaStaging");
            AtualizarBotoes();
            AtualizarResumo();
        }

        async Task DescartarAsync()
        {
            if (_executandoAcaoDeArquivo || !campo.PermiteAlterar(Escopo()) || lista.SelectedItem is not LinhaDeArquivo alvo) return;
            _executandoAcaoDeArquivo = true;
            Confirmar.IsEnabled = barra.IsEnabled = lista.IsEnabled = false;
            try
            {
                if (await campo.Acoes.ExecutarAsync([alvo.Alvo], new DialogosDiff(this)))
                {
                    arquivos = await campo.Recarregar();
                    Exibir();
                }
            }
            finally
            {
                _executandoAcaoDeArquivo = false;
                Confirmar.IsEnabled = barra.IsEnabled = lista.IsEnabled = true;
                AtualizarBotoes();
            }
        }

        async Task VerDiffAsync()
        {
            if (_executandoAcaoDeArquivo || lista.SelectedItem is not LinhaDeArquivo linha) return;
            _executandoAcaoDeArquivo = true;
            Confirmar.IsEnabled = barra.IsEnabled = lista.IsEnabled = false;
            try
            {
                await campo.VerDiff(this, linha.Alvo, Escopo());
                if (campo.Resumir is null) return;
                arquivos = await campo.Recarregar();
                Exibir();
            }
            finally
            {
                _executandoAcaoDeArquivo = false;
                Confirmar.IsEnabled = barra.IsEnabled = lista.IsEnabled = true;
                AtualizarBotoes();
            }
        }

        seletor.SelectionChanged += (_, _) => Exibir();
        lista.SelectionChanged += (_, _) => AtualizarBotoes();
        lista.AddHandler(CheckBox.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is CheckBox { DataContext: LinhaDeArquivo linha }) lista.SelectedItem = linha;
            AtualizarBotoes();
            AtualizarResumo();
        }));
        lista.MouseDoubleClick += async (_, e) =>
        {
            if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(lista, origem) is ListBoxItem)
                await VerDiffAsync();
        };
        diff.Click += async (_, _) => await VerDiffAsync();
        marcarNovos.Click += (_, _) =>
        {
            foreach (var linha in linhas.Where(l => AcoesEmArquivosLocais.EhNovo(l.Alvo.Arquivo))) linha.Marcado = true;
            AtualizarBotoes();
            AtualizarResumo();
        };
        descartar.Click += async (_, _) => await DescartarAsync();

        Incluir(instrucao);
        Incluir(barra);
        Incluir(lista);
        Exibir();
    }

    void ExibirResumoDoCommit(ResumoDoCommit resumo)
    {
        ResumoDoRodape.Visibility = Visibility.Visible;
        TotalDoCommit.Text = resumo.Total;
        ResumoDoRodape.ToolTip = string.Join(Environment.NewLine, resumo.Projetos.Select(p => p.Texto));
        var fora = resumo.Projetos.Where(p => p.Motivo is not null).ToArray();
        ProjetosForaDoCommit.Text = fora.Length == 1 ? fora[0].Texto
            : fora.Length > 1 ? Textos.Formatar("CommitResumoProjetosDeFora", fora.Length) : "";
        ProjetosForaDoCommit.Visibility = fora.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    ListBox CriarListaDaPrevia()
    {
        var lista = new ListBox
        {
            MaxHeight = 240,
            Style = (Style)FindResource("Lista.Virtualizada"),
            ItemTemplate = (DataTemplate)FindResource("LinhaDaPreviaDeCommit"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(lista, Textos.Ler("FormPreviaArquivos"));
        ScrollViewer.SetHorizontalScrollBarVisibility(lista, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(lista, true);
        lista.GroupStyle.Add(new GroupStyle { HeaderTemplate = (DataTemplate)FindResource("GrupoDaPreviaDeCommit") });
        return lista;
    }
}
