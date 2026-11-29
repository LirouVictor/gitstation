using System.Windows;
using System.Windows.Controls;
using GitStation.App.Modulos.Diff;

namespace GitStation.App.Modulos.OperacoesLote.Formulario;

public partial class JanelaDeFormulario
{
    sealed class LinhaDeArquivo(AlvoDeArquivoLocal alvo)
    {
        public AlvoDeArquivoLocal Alvo { get; } = alvo;
        public string Texto => Alvo.Texto;
        public bool Marcado { get; set; }
    }

    void AdicionarArquivosLocais(CampoArquivosLocais campo)
    {
        var instrucao = Rotulo("");
        var seletor = _opcoes.Find(o => o.Campo.Chave == campo.ChaveDoEscopo).Combo;
        string Escopo() => seletor.SelectedItem as string ?? "";
        var arquivos = campo.Arquivos;
        var lista = new ListBox
        {
            MaxHeight = 240,
            Style = (Style)FindResource("Lista.Virtualizada"),
            ItemTemplate = Modelo("<CheckBox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' IsChecked='{Binding Marcado, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}' Content='{Binding Texto}' ToolTip='{Binding Texto}' Margin='2'/>"),
        };
        var barra = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        Button Botao(string texto)
        {
            var botao = new Button { Content = texto, IsEnabled = false, Margin = new Thickness(0, 0, 6, 0) };
            barra.Children.Add(botao);
            return botao;
        }

        var diff = Botao("Ver diff");
        var marcarNovos = Botao("Marcar novos");
        var excluir = Botao("Excluir novos…");
        var descartar = Botao("Descartar alterações…");
        var linhas = new List<LinhaDeArquivo>();

        void AtualizarBotoes()
        {
            diff.IsEnabled = lista.SelectedItem is LinhaDeArquivo;
            var podeAlterar = campo.PermiteAlterar(Escopo());
            marcarNovos.IsEnabled = podeAlterar && linhas.Any(l => AcoesEmArquivosLocais.PodeAlterar(l.Alvo.Arquivo, true) && !l.Marcado);
            excluir.IsEnabled = podeAlterar && linhas.Any(l => l.Marcado && AcoesEmArquivosLocais.PodeAlterar(l.Alvo.Arquivo, true));
            descartar.IsEnabled = podeAlterar && linhas.Any(l => l.Marcado && AcoesEmArquivosLocais.PodeAlterar(l.Alvo.Arquivo, false));
        }

        void Exibir()
        {
            var marcados = linhas.Where(l => l.Marcado).Select(l => l.Alvo).ToHashSet();
            var escopo = Escopo();
            linhas = arquivos.Where(a => campo.Inclui(a, escopo)).Select(a => new LinhaDeArquivo(a) { Marcado = marcados.Contains(a) }).ToList();
            lista.ItemsSource = linhas;
            instrucao.Text = linhas.Count == 0 ? "Nenhum arquivo neste escopo."
                : campo.PermiteAlterar(escopo) ? "Marque os arquivos para excluir os novos ou descartar alterações."
                : "O commit usa as versões em staging.";
            AtualizarBotoes();
        }

        async Task AlterarAsync(bool apagar)
        {
            if (_executandoAcaoDeArquivo || !campo.PermiteAlterar(Escopo())) return;
            _executandoAcaoDeArquivo = true;
            Confirmar.IsEnabled = barra.IsEnabled = lista.IsEnabled = false;
            try
            {
                if (await campo.Acoes.ExecutarAsync([.. linhas.Where(l => l.Marcado).Select(l => l.Alvo)], apagar, new DialogosDiff(this)))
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
            if (lista.SelectedItem is LinhaDeArquivo linha) await campo.VerDiff(this, linha.Alvo, Escopo());
        }

        seletor.SelectionChanged += (_, _) => Exibir();
        lista.SelectionChanged += (_, _) => AtualizarBotoes();
        lista.AddHandler(CheckBox.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is CheckBox { DataContext: LinhaDeArquivo linha }) lista.SelectedItem = linha;
            AtualizarBotoes();
        }));
        lista.MouseDoubleClick += async (_, e) =>
        {
            if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(lista, origem) is ListBoxItem)
                await VerDiffAsync();
        };
        diff.Click += async (_, _) => await VerDiffAsync();
        marcarNovos.Click += (_, _) =>
        {
            foreach (var linha in linhas.Where(l => AcoesEmArquivosLocais.PodeAlterar(l.Alvo.Arquivo, true))) linha.Marcado = true;
            lista.Items.Refresh();
            AtualizarBotoes();
        };
        excluir.Click += async (_, _) => await AlterarAsync(true);
        descartar.Click += async (_, _) => await AlterarAsync(false);

        Corpo.Children.Add(instrucao);
        Corpo.Children.Add(lista);
        Corpo.Children.Add(barra);
        Exibir();
    }
}
