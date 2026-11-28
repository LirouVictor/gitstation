using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

/// <summary>O que não vai para o Monaco: imagem antes e depois, ou um aviso centralizado.</summary>
public partial class PainelPrevia : UserControl
{
    public PainelPrevia() => InitializeComponent();

    /// <summary>Texto mostrado agora (aviso ou motivo); vazio quando há imagem na tela.</summary>
    public string Mensagem => Vazio.Visibility == Visibility.Visible ? Vazio.Text : "";

    /// <summary>Aviso no lugar do diff: lista vazia, carregando, erro, binário.</summary>
    public void MostrarMensagem(string texto)
    {
        PreviaDeImagens.Visibility = Visibility.Collapsed;
        ImagemEsq.Source = ImagemDir.Source = null;
        Vazio.Text = texto;
        Vazio.Visibility = Visibility.Visible;
    }

    /// <summary>Arquivo que não é texto: a imagem dos dois lados, ou o motivo de não comparar.</summary>
    public void Mostrar(ModeloDiff modelo, string rotuloEsquerdo, string rotuloDireito)
    {
        if (modelo.Motivo != SemTexto.Imagem)
        {
            MostrarMensagem(Motivo(modelo.Motivo));
            return;
        }
        Vazio.Visibility = Visibility.Collapsed;
        PreviaDeImagens.Visibility = Visibility.Visible;
        (RotuloEsq.Text, RotuloDir.Text) = (rotuloEsquerdo, rotuloDireito);
        PreencherImagem(ImagemEsq, SemImagemEsq, modelo.ImagemEsquerda);
        PreencherImagem(ImagemDir, SemImagemDir, modelo.ImagemDireita);
    }

    internal static string Motivo(SemTexto motivo) => motivo switch
    {
        SemTexto.Binario => "Arquivo binário: o conteúdo não dá para comparar como texto.",
        SemTexto.MuitoGrande => "Arquivo grande demais para comparar aqui (mais de 32 MB).",
        _ => "Sem conteúdo para comparar (submódulo ou caminho que não é um arquivo).",
    };

    static void PreencherImagem(Image imagem, TextBlock mensagem, byte[]? bytes)
    {
        mensagem.Visibility = Visibility.Visible;
        imagem.Source = null;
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

    /// <summary>Decodifica já no tamanho de tela (até 1600 px no lado maior): uma foto grande não ocupa centenas de MB.</summary>
    internal static BitmapImage DecodificarPrevia(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var quadro = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var (largura, altura) = (quadro.PixelWidth, quadro.PixelHeight);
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
}
