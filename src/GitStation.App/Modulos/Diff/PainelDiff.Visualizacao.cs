using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GitStation.App.Modulos.Diff.Rolagem;
using GitStation.App.Modulos.Diff.Texto;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    List<LinhaUnificada> _unificadas = [];

    void AoTrocarColunas(object sender, RoutedEventArgs e) => Desenhar(true);

    void AtualizarColunas(VistaDiff vista)
    {
        var unica = Unificado.IsChecked == true;
        EditorUnificado.Visibility = unica ? Visibility.Visible : Visibility.Collapsed;
        var quebrado = Quebrar.IsChecked == true;
        EditorUnificado.WordWrap = quebrado;
        Quebrado.Visibility = quebrado && !unica ? Visibility.Visible : Visibility.Collapsed;
        Quebrado.ItemsSource = quebrado && !unica ? vista.Esq.Zip(vista.Dir, (e, d) => new LinhaQuebrada(e, d)).ToArray() : null;
        Grade.Visibility = unica || quebrado ? Visibility.Hidden : Visibility.Visible;
        if (!unica) return;
        _unificadas = VistaUnificada.Montar(vista);
        EditorUnificado.Text = string.Join('\n', _unificadas.Select(l => l.Texto));
    }

    sealed record LinhaQuebrada(LinhaVista E, LinhaVista D)
    {
        public string Antes => Rotular(E, "-");
        public string Depois => Rotular(D, "+");
        static string Rotular(LinhaVista linha, string sinal) => linha.Numero == 0 ? linha.Texto :
            $"{linha.Numero} {(linha.Tipo == TipoLinha.Igual ? " " : sinal)} {linha.Texto}";
    }

    void AoAbrirDobraQuebrada(object sender, MouseButtonEventArgs e)
    {
        if (Quebrado.SelectedItem is LinhaQuebrada { D.Tipo: TipoLinha.Dobra } linha) ExpandirDobra(linha.D);
    }

    void AoAbrirDobraUnificada(object sender, MouseButtonEventArgs e)
    {
        var i = EditorUnificado.TextArea.Caret.Line - 1;
        if (i < _unificadas.Count && _unificadas[i].Origem.Tipo == TipoLinha.Dobra) ExpandirDobra(_unificadas[i].Origem);
    }

    static void PreencherImagem(Image imagem, TextBlock mensagem, byte[]? bytes)
    {
        mensagem.Visibility = Visibility.Visible;
        if (bytes is null)
        {
            mensagem.Text = "Sem imagem nesta versão";
            return;
        }

        try
        {
            imagem.Source = DecodificarPrevia(bytes);
            mensagem.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException)
        {
            mensagem.Text = "Prévia indisponível para este arquivo";
        }
    }

    internal static BitmapImage DecodificarPrevia(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var quadro = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var largura = quadro.PixelWidth;
        var altura = quadro.PixelHeight;
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (largura >= altura) bitmap.DecodePixelWidth = Math.Min(largura, 1600);
        else bitmap.DecodePixelHeight = Math.Min(altura, 1600);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    void Desenhar(bool manterPosicao)
    {
        if (_arquivo is null || _modelo is not { Motivo: SemTexto.Nao } modelo) return;
        var linhaArquivo = manterPosicao && _vista is { } antiga ? antiga.LinhaDoArquivo((int)(Rolagem.Y(1) / Direito.AlturaLinha)) : 0;
        var x = manterPosicao ? Rolagem.X : 0;
        var vista = new MontadorVista(modelo, ChaveIgnorar.IsChecked == true, ChaveRecolher.IsChecked == true, _abertos, _contexto, ChaveFim.IsChecked == true, _expansoes).Montar();
        _vista = vista;
        AtualizarColunas(vista);
        var aviso = NotasDiff.Aviso(modelo);
        if (ChaveRecolher.IsChecked == true && _abertos.Count == 0 && vista.Blocos.Count > 0 && !vista.Dir.Any(l => l.Tipo == TipoLinha.Dobra))
            aviso = ("Recolher não tem efeito: não há trecho igual longo o suficiente.  " + aviso).TrimEnd();
        Aviso.Text = aviso;
        Aviso.Visibility = aviso.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var colunas = Math.Max(PainelTexto.Colunas(vista.Esq), PainelTexto.Colunas(vista.Dir));
        Esquerdo.Mostrar(vista.Esq, colunas);
        Direito.Mostrar(vista.Dir, colunas);
        Esquerdo.LimparRealce();
        Direito.LimparRealce();
        _atual = -1;
        Faixas.Configurar(_cores, vista.Blocos);
        var h = Direito.AlturaLinha;
        var largura = (colunas + 2) * Esquerdo.Janela.LarguraCaractere;
        MapaRolagem Criar(double tela) => new(vista.Ancoras, [vista.Esq.Count, vista.Dir.Count], h, tela);
        double Posicao(MapaRolagem m) => manterPosicao ? m.UDeY(1, vista.LinhaDoPainelDireito(linhaArquivo) * h) : 0;
        Rolagem.DefinirMapa(Criar, largura, Posicao, x);
        ReguaArquivo.Configurar(_cores, Marcas(vista, Rolagem.Mapa!, h));
        Info.Text = $"{Core.Plural.De(modelo.Dir.Count, "linha")}   •   {Core.Plural.De(vista.Blocos.Count, "mudança")}   •   +{vista.Adicionadas}  −{vista.Removidas}";
        var n = vista.Blocos.Count;
        DefinirFicha(n == 0 ? "Sem mudanças" : n == 1 ? "1 mudança" : $"{n} mudanças", false);
        AoMover();
    }

    List<MarcaRegua> Marcas(VistaDiff vista, MapaRolagem mapa, double h)
    {
        var marcas = new List<MarcaRegua>(vista.Blocos.Count);
        if (mapa.Altura <= 0) return marcas;
        foreach (var b in vista.Blocos)
        {
            var (painel, linha) = b.DRows > 0 ? (1, b.DRow) : (0, b.ERow);
            var inicio = mapa.Unificado(painel, linha * h) / mapa.Altura;
            var tamanho = Math.Max(b.ERows, b.DRows) * h / mapa.Altura;
            var (e, d) = b.Motivo is not null ? (_cores.Ambar, _cores.Ambar) : (_cores.Perigo, _cores.Sucesso);
            marcas.Add(new(inicio, tamanho, b.ERows > 0 ? e : null, b.DRows > 0 ? d : null));
        }
        return marcas;
    }

    void Realcar(BlocoVista b)
    {
        // Só inserção (ou só remoção): o lado vazio realça a linha onde o trecho entraria.
        Esquerdo.Realcar(b.ERow + 1, b.ERow + Math.Max(1, b.ERows) + 1);
        Direito.Realcar(b.DRow + 1, b.DRow + Math.Max(1, b.DRows) + 1);
    }

    void DefinirFicha(string texto, bool ambar)
    {
        Ficha.Visibility = Visibility.Visible;
        TextoFicha.Text = texto;
        TextoFicha.Foreground = ambar ? _cores.Pincel(_cores.Ambar) : (Brush)FindResource("TextFillColorPrimaryBrush");
    }

    void AoMover()
    {
        if (Rolagem.Mapa is not { Altura: > 0 } mapa) return;
        Faixas.Redesenhar(Rolagem.Y(0), Rolagem.Y(1), Direito.AlturaLinha);
        var tela = Math.Min(1, Rolagem.Viewport / mapa.Altura);
        ReguaArquivo.Posicionar(mapa.Maximo > 0 ? Rolagem.U / mapa.Maximo * (1 - tela) : 0, tela);
    }

    void AoRegua(double fracao, bool arrastando)
    {
        if (Rolagem.Mapa is not { } mapa) return;
        Rolagem.IrPara(Rolagem.X, (fracao * mapa.Altura) - (Rolagem.Viewport / 2), arrastando);
    }

    void AoContexto(object sender, SelectionChangedEventArgs e)
    {
        if (Contexto.SelectedItem is not ComboBoxItem item || !int.TryParse(item.Content?.ToString(), out _contexto)) return;
        _abertos.Clear();
        _expansoes.Clear();
        Desenhar(true);
    }

    void ExpandirDobra(LinhaVista dobra)
    {
        var atual = _expansoes.GetValueOrDefault(dobra.Dobra);
        if (Keyboard.Modifiers == ModifierKeys.Shift) atual.Inicio += 20;
        else if (Keyboard.Modifiers == ModifierKeys.Control) atual.Fim += 20;
        else { AbrirDobra(dobra); return; }
        _expansoes[dobra.Dobra] = atual;
        Desenhar(true);
    }

    void AbrirDobra(LinhaVista dobra)
    {
        _abertos.Add(dobra.Dobra);
        Desenhar(manterPosicao: true);
    }
}
