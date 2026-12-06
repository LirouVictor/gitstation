namespace GitStation.App.Controles;

public enum ModoDaBarra { Capsula, SoIcone, Linhas, Transbordo }

/// <summary>Posição de uma pílula na barra. <see cref="Oculta"/>: não coube e foi para o menu da pílula de transbordo.</summary>
public readonly record struct PosicaoNaBarra(double X, double Y, double Largura, int Linha, bool Oculta = false);

public sealed record LayoutDaBarra(ModoDaBarra Modo, IReadOnlyList<PosicaoNaBarra> Posicoes, double Largura, double Altura);

/// <summary>
/// Regra responsiva da barra, sem WPF: cabe com texto (cápsula) → cabe só com ícones → quebra em linhas.
/// Numa linha única, a largura que sobra é dividida entre as pílulas (sem buraco antes da última).
/// <c>comNome</c> (barra flutuante) pula o "só ícones": sem espaço, as pílulas quebram em linhas sem perder o nome. Com
/// <c>transbordo</c> (índice da pílula Mais), a barra fica numa linha só: a pílula de transbordo nunca sai, e as que não
/// cabem, a partir da primeira que não coube, ficam ocultas para irem ao menu dela.
/// </summary>
public static class CalculoDaBarra
{
    public static LayoutDaBarra Calcular(
        IReadOnlyList<double> completas, IReadOnlyList<double> compactas, double disponivel, double alturaDoItem, double espaco,
        bool comNome = false, int transbordo = -1)
    {
        if (double.IsInfinity(disponivel)) return EmLinha(ModoDaBarra.Capsula, completas, Total(completas, espaco), alturaDoItem, espaco);
        if (Total(completas, espaco) <= disponivel) return EmLinha(ModoDaBarra.Capsula, completas, disponivel, alturaDoItem, espaco);
        if (comNome && transbordo >= 0 && transbordo < completas.Count) return ComTransbordo(completas, disponivel, alturaDoItem, espaco, transbordo);
        if (comNome) return EmLinhas(completas, disponivel, alturaDoItem, espaco);
        if (Total(compactas, espaco) <= disponivel) return EmLinha(ModoDaBarra.SoIcone, compactas, disponivel, alturaDoItem, espaco);
        return EmLinhas(compactas, disponivel, alturaDoItem, espaco);
    }

    internal static double Total(IReadOnlyList<double> larguras, double espaco) =>
        larguras.Sum() + (espaco * Math.Max(0, larguras.Count - 1));

    static LayoutDaBarra EmLinha(ModoDaBarra modo, IReadOnlyList<double> larguras, double disponivel, double altura, double espaco)
    {
        var sobra = larguras.Count == 0 ? 0 : (disponivel - Total(larguras, espaco)) / larguras.Count;
        var posicoes = new List<PosicaoNaBarra>(larguras.Count);
        var x = 0.0;
        foreach (var largura in larguras)
        {
            posicoes.Add(new PosicaoNaBarra(x, 0, largura + sobra, 0));
            x += largura + sobra + espaco;
        }

        return new LayoutDaBarra(modo, posicoes, disponivel, larguras.Count == 0 ? 0 : altura);
    }

    // Corta na primeira que não cabe (e não pula para uma menor depois dela): a ordem da barra continua a mesma do menu.
    static LayoutDaBarra ComTransbordo(IReadOnlyList<double> larguras, double disponivel, double altura, double espaco, int transbordo)
    {
        var visiveis = new bool[larguras.Count];
        visiveis[transbordo] = true;
        var usado = larguras[transbordo];
        for (var i = 0; i < larguras.Count; i++)
        {
            if (i == transbordo) continue;
            if (usado + espaco + larguras[i] > disponivel) break;
            visiveis[i] = true;
            usado += espaco + larguras[i];
        }

        var sobra = Math.Max(0, disponivel - usado) / visiveis.Count(v => v);
        var posicoes = new List<PosicaoNaBarra>(larguras.Count);
        var x = 0.0;
        for (var i = 0; i < larguras.Count; i++)
        {
            if (!visiveis[i])
            {
                posicoes.Add(new PosicaoNaBarra(0, 0, 0, 0, Oculta: true));
                continue;
            }

            posicoes.Add(new PosicaoNaBarra(x, 0, larguras[i] + sobra, 0));
            x += larguras[i] + sobra + espaco;
        }

        return new LayoutDaBarra(ModoDaBarra.Transbordo, posicoes, Math.Max(disponivel, usado), altura);
    }

    static LayoutDaBarra EmLinhas(IReadOnlyList<double> larguras, double disponivel, double altura, double espaco)
    {
        var posicoes = new List<PosicaoNaBarra>(larguras.Count);
        var (x, linha) = (0.0, 0);
        foreach (var largura in larguras)
        {
            if (x > 0 && x + largura > disponivel) (x, linha) = (0, linha + 1);
            posicoes.Add(new PosicaoNaBarra(x, linha * (altura + espaco), largura, linha));
            x += largura + espaco;
        }

        return new LayoutDaBarra(ModoDaBarra.Linhas, posicoes, disponivel, ((linha + 1) * altura) + (linha * espaco));
    }
}
