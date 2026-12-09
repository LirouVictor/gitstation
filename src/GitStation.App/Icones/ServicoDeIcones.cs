using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Icones;

public enum UsoDoIcone { App, Comando, Grupo, Projeto }

/// <summary>
/// Resolve e carrega os ícones personalizados. O cache guarda só os arquivos das preferências atuais, por largura e versão,
/// congelados (<c>Freeze</c>, compartilháveis). GIF fica no tamanho original porque quem anima é a biblioteca. Arquivo ausente ou
/// inválido devolve nulo e o ícone padrão continua valendo. O cache é só de imagens; <see cref="Compartilhado"/>
/// existe para os controles, que o XAML cria sem injeção.
/// </summary>
public sealed class ServicoDeIcones
{
    const int LarguraDeDecodificacao = 96;

    /// <summary>Largura da decodificação usada pelo quadro de edição (zoom até 200% sem borrar).</summary>
    public const int LarguraGrande = 400;

    readonly IPreferenciasDeAparencia _preferencias;
    readonly IServicoDeTema _tema;
    readonly object _trava = new();
    readonly Dictionary<string, Dictionary<int, (long Marca, ImageSource Imagem)>> _cache = new(StringComparer.OrdinalIgnoreCase);
    IconesPersonalizados _icones;
    HashSet<string> _caminhosConfigurados;

    public ServicoDeIcones(IPreferenciasDeAparencia preferencias, IServicoDeTema tema, IMessenger mensageiro)
    {
        (_preferencias, _tema) = (preferencias, tema);
        _icones = preferencias.Valor.Icones;
        _caminhosConfigurados = CaminhosConfigurados(_icones);
        preferencias.Alterado += AoMudarPreferencias;
        mensageiro.Register<ServicoDeIcones, TemaMudou>(this, static (r, _) => r.Alterado?.Invoke());
    }

    public static ServicoDeIcones? Compartilhado { get; set; }

    /// <summary>Preferências de ícones ou o tema mudaram: os controles se refazem.</summary>
    public event Action? Alterado;

    public bool ReduzirMovimento => _preferencias.Valor.ReduzirMovimento;

    public string? Caminho(UsoDoIcone uso, string? id)
    {
        var icones = _preferencias.Valor.Icones;
        return uso switch
        {
            UsoDoIcone.App => icones.DoApp(_tema.Atual.Id),
            UsoDoIcone.Comando when id is not null => icones.De(AlvoDeIcone.Comando, id),
            UsoDoIcone.Grupo when id is not null => icones.De(AlvoDeIcone.Grupo, id),
            UsoDoIcone.Projeto when id is not null => icones.De(AlvoDeIcone.Projeto, id),
            _ => null,
        };
    }

    /// <summary>Zoom (fator, 1 = 100%) do ícone. Só o ícone do app tem zoom; vale como transformação, sem nova decodificação.</summary>
    public double Zoom(UsoDoIcone uso) => uso == UsoDoIcone.App ? _preferencias.Valor.Icones.ZoomDoApp(_tema.Atual.Id) / 100.0 : 1.0;

    /// <summary>O logo do GitStation, quando não há ícone personalizado para o tema.</summary>
    public static ImageSource IconePadrao() => IconeDoLogo.Criar();

    public ImageSource? Imagem(string caminho, int largura = LarguraDeDecodificacao)
    {
        if (CaminhoCompleto(caminho) is not { } completo) return null;
        var arquivo = new FileInfo(completo);
        if (!arquivo.Exists)
        {
            lock (_trava) _cache.Remove(completo);
            return null;
        }
        var marca = arquivo.LastWriteTimeUtc.Ticks ^ arquivo.Length;
        lock (_trava)
            if (_cache.TryGetValue(completo, out var existentes)
                && existentes.TryGetValue(largura, out var guardado) && guardado.Marca == marca)
                return guardado.Imagem;

        var imagem = Decodificar(completo, largura);
        if (imagem is null) return null;
        lock (_trava)
        {
            if (!_caminhosConfigurados.Contains(completo)) return imagem;
            if (!_cache.TryGetValue(completo, out var imagens)) _cache[completo] = imagens = [];
            imagens[largura] = (marca, imagem);
        }
        return imagem;
    }

    void AoMudarPreferencias(PreferenciasDeAparencia preferencias)
    {
        lock (_trava)
        {
            if (!ReferenceEquals(_icones, preferencias.Icones))
            {
                _icones = preferencias.Icones;
                _caminhosConfigurados = CaminhosConfigurados(_icones);
                foreach (var caminho in _cache.Keys.Where(c => !_caminhosConfigurados.Contains(c)).ToArray())
                    _cache.Remove(caminho);
            }
        }
        Alterado?.Invoke();
    }

    static HashSet<string> CaminhosConfigurados(IconesPersonalizados icones) =>
        icones.PorTema.Values.Concat(icones.Comandos.Values).Concat(icones.Grupos.Values).Concat(icones.Projetos.Values)
            .Select(CaminhoCompleto).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    static string? CaminhoCompleto(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) return null;
        try { return Path.GetFullPath(caminho); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    static BitmapImage? Decodificar(string caminho, int largura)
    {
        try
        {
            // Pelo fluxo: o arquivo não fica preso (o usuário pode trocá-lo ou apagá-lo) e um arquivo inválido falha aqui, sem vazar alça.
            using var fluxo = File.OpenRead(caminho);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (!IconesPersonalizados.EhGif(caminho)) bmp.DecodePixelWidth = largura;
            bmp.StreamSource = fluxo;
            bmp.EndInit();
            bmp.Freeze();
            return IconesPersonalizados.EhGif(caminho) ? ParaAnimar(caminho) : bmp;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // A biblioteca de GIF relê os quadros pelo UriSource; só chega aqui um GIF que já foi decodificado com sucesso acima.
    static BitmapImage ParaAnimar(string caminho)
    {
        var gif = new BitmapImage();
        gif.BeginInit();
        gif.CacheOption = BitmapCacheOption.OnLoad;
        gif.UriSource = new Uri(caminho, UriKind.Absolute);
        gif.EndInit();
        gif.Freeze();
        return gif;
    }
}
