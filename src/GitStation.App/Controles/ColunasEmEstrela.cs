using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GitStation.App.Controles;

/// <summary>
/// Divide a largura das colunas em estrela de uma <see cref="DataGrid"/> sem transbordar. O DataGrid do WPF erra quando alguma coluna
/// bate no MinWidth (a soma passava da área em 2 a 20 px, e a barra horizontal cobria a última linha) e não refaz a divisão quando a
/// barra vertical aparece. Aqui a divisão é feita com os mínimos já resolvidos e entregue como pesos que nenhuma coluna precisa travar:
/// o DataGrid só multiplica. Os pesos de partida (XAML, layout salvo ou arraste do usuário) continuam valendo para a próxima largura.
/// </summary>
internal sealed class ColunasEmEstrela
{
    // Sobra de 1 px: o arredondamento do layout pode somar meio pixel por coluna.
    const double Folga = 1;

    static readonly DependencyPropertyDescriptor Largura = DependencyPropertyDescriptor.FromProperty(DataGridColumn.WidthProperty, typeof(DataGridColumn));
    static readonly DependencyPropertyDescriptor Visibilidade = DependencyPropertyDescriptor.FromProperty(DataGridColumn.VisibilityProperty, typeof(DataGridColumn));

    readonly DataGrid _grade;
    readonly Dictionary<DataGridColumn, double> _pesos = [];
    readonly Dictionary<DataGridColumn, DataGridLength> _definidas = [];
    bool _ajustando;
    bool _agendado;

    internal ColunasEmEstrela(DataGrid grade)
    {
        _grade = grade;
        foreach (var coluna in grade.Columns)
        {
            if (coluna.Width.IsStar) _pesos[coluna] = coluna.Width.Value;
            Largura.AddValueChanged(coluna, AoMudarLargura);
            Visibilidade.AddValueChanged(coluna, AoMudarVisibilidade);
        }

        grade.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(AoRolar));
        grade.Loaded += (_, _) => Agendar();
    }

    /// <summary>Peso de partida da coluna (o do XAML, do layout salvo ou do último arraste); 0 se ela não é em estrela.</summary>
    internal double Peso(DataGridColumn coluna) => _pesos.GetValueOrDefault(coluna);

    /// <summary>Larguras em pixels para a área dada: mínimos travados primeiro, o resto na proporção dos pesos.</summary>
    internal static IReadOnlyList<double> Dividir(double area, IReadOnlyList<(double Peso, double Minimo)> colunas)
    {
        var larguras = new double[colunas.Count];
        var livres = Enumerable.Range(0, colunas.Count).Where(i => colunas[i].Peso > 0).ToList();
        foreach (var i in Enumerable.Range(0, colunas.Count).Except(livres)) larguras[i] = colunas[i].Minimo;
        var resto = area - larguras.Sum();
        while (livres.Count > 0)
        {
            var porPeso = Math.Max(0, resto) / livres.Sum(i => colunas[i].Peso);
            var travadas = livres.Where(i => colunas[i].Peso * porPeso < colunas[i].Minimo).ToList();
            if (travadas.Count == 0)
            {
                foreach (var i in livres) larguras[i] = colunas[i].Peso * porPeso;
                break;
            }

            foreach (var i in travadas)
            {
                larguras[i] = colunas[i].Minimo;
                resto -= colunas[i].Minimo;
                livres.Remove(i);
            }
        }

        return larguras;
    }

    void AoMudarLargura(object? origem, EventArgs e)
    {
        if (_ajustando || origem is not DataGridColumn coluna) return;
        var largura = coluna.Width;
        // O DataGrid regrava a largura a cada layout (só o valor exibido muda): isso não é escolha de ninguém.
        if (_definidas.TryGetValue(coluna, out var definida) && definida.UnitType == largura.UnitType && definida.Value.Equals(largura.Value)) return;
        if (largura.IsStar) _pesos[coluna] = largura.Value;
        else _pesos.Remove(coluna);
        _definidas.Remove(coluna);
        Agendar();
    }

    void AoMudarVisibilidade(object? origem, EventArgs e) => Agendar();

    void AoRolar(object origem, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0) Agendar();
    }

    void Agendar()
    {
        if (_agendado) return;
        _agendado = true;
        _grade.Dispatcher.BeginInvoke(() => { _agendado = false; Ajustar(); }, DispatcherPriority.Loaded);
    }

    void Ajustar()
    {
        if (Visuais.Descendentes(_grade).OfType<ScrollViewer>().FirstOrDefault() is not { ViewportWidth: > 0 } rolagem) return;
        var visiveis = _grade.Columns.Where(c => c.Visibility == Visibility.Visible).ToList();
        var estrelas = visiveis.Where(_pesos.ContainsKey).ToList();
        if (estrelas.Count == 0) return;
        var fixas = visiveis.Except(estrelas).Sum(c => c.ActualWidth);
        var area = rolagem.ViewportWidth - fixas - Folga;
        var larguras = Dividir(area, [.. estrelas.Select(c => (_pesos[c], c.MinWidth))]);
        _ajustando = true;
        try
        {
            for (var i = 0; i < estrelas.Count; i++)
            {
                var nova = new DataGridLength(Math.Round(larguras[i], 2), DataGridLengthUnitType.Star);
                _definidas[estrelas[i]] = nova;
                if (!estrelas[i].Width.IsStar || !estrelas[i].Width.Value.Equals(nova.Value)) estrelas[i].Width = nova;
            }
        }
        finally { _ajustando = false; }
    }
}
