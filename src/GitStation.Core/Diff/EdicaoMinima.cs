namespace GitStation.Core.Diff;

/// <summary>
/// Menor edição entre duas listas de linhas (Myers, em espaço linear). A ordem de busca e os desempates são os do Differ do
/// DiffPlex 1.9, que antes fazia esta conta: os blocos saem iguais. A diferença é o trabalho: o DiffPlex percorre todas as
/// diagonais, mesmo as que já saíram de um dos textos, e custa o quadrado das linhas novas quando uma linha alterada
/// encosta num acréscimo grande. Aqui só entram as diagonais ainda dentro dos dois textos.
/// </summary>
internal sealed class EdicaoMinima
{
    enum Passo { Direita, Baixo, Esquerda, Cima }

    readonly CancellationToken _cancelar;
    readonly int[] _a;
    readonly int[] _b;
    readonly bool[] _mudouA;
    readonly bool[] _mudouB;
    int[] _ida = [];
    int[] _volta = [];

    internal EdicaoMinima(ReadOnlySpan<string> a, ReadOnlySpan<string> b, CancellationToken cancelar = default)
    {
        _cancelar = cancelar;
        (_a, _b) = (new int[a.Length], new int[b.Length]);
        (_mudouA, _mudouB) = (new bool[a.Length], new bool[b.Length]);
        if (a.Length <= b.Length) Numerar(a, _a, b, _b);
        else Numerar(b, _b, a, _a);
    }

    /// <summary>Diagonais percorridas: a medida do trabalho, que os testes limitam sem depender do relógio.</summary>
    internal long Passos { get; private set; }

    internal List<Bloco> Calcular()
    {
        if (!MarcarSemEscolha())
        {
            (_ida, _volta) = (new int[_a.Length + _b.Length + 2], new int[_a.Length + _b.Length + 2]);
            Marcar(0, _a.Length, 0, _b.Length);
        }
        return Juntar();
    }

    /// <summary>Mesmo número para linhas iguais; -1 para as do lado maior que não existem no menor.</summary>
    static void Numerar(ReadOnlySpan<string> menor, int[] doMenor, ReadOnlySpan<string> maior, int[] doMaior)
    {
        var numeros = new Dictionary<string, int>(menor.Length, StringComparer.Ordinal);
        for (var i = 0; i < menor.Length; i++)
        {
            if (!numeros.TryGetValue(menor[i], out var numero)) numeros.Add(menor[i], numero = numeros.Count);
            doMenor[i] = numero;
        }
        for (var i = 0; i < maior.Length; i++) doMaior[i] = numeros.GetValueOrDefault(maior[i], -1);
    }

    /// <summary>
    /// Sem as linhas que só existem de um lado, os dois textos ficam iguais (ou vazios): só há uma menor edição, e ela sai
    /// sem busca. É o caso de um texto trocado por outro e o de linhas reindentadas junto de linhas novas.
    /// </summary>
    bool MarcarSemEscolha()
    {
        var comuns = new bool[Math.Min(_a.Length, _b.Length)];
        var (menor, maior) = _a.Length <= _b.Length ? (_a, _b) : (_b, _a);
        foreach (var numero in maior)
        {
            if (numero >= 0) comuns[numero] = true;
        }
        var j = 0;
        foreach (var numero in menor)
        {
            if (!comuns[numero]) continue;
            while (j < maior.Length && maior[j] < 0) j++;
            if (j == maior.Length || maior[j++] != numero) return false;
        }
        while (j < maior.Length && maior[j] < 0) j++;
        if (j < maior.Length) return false;

        var (mudouMenor, mudouMaior) = _a.Length <= _b.Length ? (_mudouA, _mudouB) : (_mudouB, _mudouA);
        for (var i = 0; i < menor.Length; i++) mudouMenor[i] = !comuns[menor[i]];
        for (var i = 0; i < maior.Length; i++) mudouMaior[i] = maior[i] < 0;
        return true;
    }

    void Marcar(int a, int fimA, int b, int fimB)
    {
        while (a < fimA && b < fimB && _a[a] == _b[b]) (a, b) = (a + 1, b + 1);
        while (a < fimA && b < fimB && _a[fimA - 1] == _b[fimB - 1]) (fimA, fimB) = (fimA - 1, fimB - 1);
        if (a == fimA || b == fimB)
        {
            Array.Fill(_mudouA, true, a, fimA - a);
            Array.Fill(_mudouB, true, b, fimB - b);
            return;
        }

        var (x, y, fimX, fimY, passo) = Meio(a, fimA, b, fimB);
        if (passo == Passo.Direita && x - 1 > a) _mudouA[--x] = true;
        else if (passo == Passo.Baixo && y - 1 > b) _mudouB[--y] = true;
        else if (passo == Passo.Esquerda && fimX < fimA) _mudouA[fimX++] = true;
        else if (passo == Passo.Cima && fimY < fimB) _mudouB[fimY++] = true;
        Marcar(a, x, b, y);
        Marcar(fimX, fimA, fimY, fimB);
    }

    /// <summary>
    /// O trecho igual por onde passa o meio da menor edição: procura do começo (ida) e do fim (volta) até os dois se
    /// encontrarem. Na diagonal k, x - y = k na ida e x - y = k + delta na volta.
    /// </summary>
    (int X, int Y, int FimX, int FimY, Passo Passo) Meio(int inicioA, int fimA, int inicioB, int fimB)
    {
        var a = _a.AsSpan(inicioA, fimA - inicioA);
        var b = _b.AsSpan(inicioB, fimB - inicioB);
        var centro = (a.Length + b.Length + 1) / 2;
        var delta = a.Length - b.Length;
        var encontraNaIda = delta % 2 != 0;
        var (ida, volta) = (_ida, _volta);
        ida[centro + 1] = 0;
        volta[centro + 1] = a.Length + 1;
        var (idaDe, idaAte, voltaDe, voltaAte) = (0, 0, 0, 0);

        for (var d = 0; d <= centro; d++)
        {
            _cancelar.ThrowIfCancellationRequested();
            (idaDe, idaAte) = Faixa(idaDe, idaAte, d);
            for (var k = idaDe; k <= idaAte; k += 2)
            {
                var desceu = k == -d || (k != d && ida[centro + k - 1] < ida[centro + k + 1]);
                var x = desceu ? ida[centro + k + 1] : ida[centro + k - 1] + 1;
                var inicio = x;
                while (x < a.Length && x - k < b.Length && a[x] == b[x - k]) x++;
                ida[centro + k] = x;
                var naVolta = k - delta;
                if (encontraNaIda && naVolta >= voltaDe && naVolta <= voltaAte && volta[centro + naVolta] <= x)
                    return (inicioA + inicio, inicioB + inicio - k, inicioA + x, inicioB + x - k, desceu ? Passo.Baixo : Passo.Direita);
            }
            // Quem saiu de um dos textos não volta. As diagonais além da ponta também saíram e só gerariam outras fora.
            while (idaDe <= idaAte && ida[centro + idaAte] > a.Length) idaAte -= 2;
            while (idaDe <= idaAte && ida[centro + idaDe] - idaDe > b.Length) idaDe += 2;

            (voltaDe, voltaAte) = Faixa(voltaDe, voltaAte, d);
            for (var k = voltaDe; k <= voltaAte; k += 2)
            {
                var recuou = k == -d || (k != d && volta[centro + k + 1] <= volta[centro + k - 1]);
                var x = recuou ? volta[centro + k + 1] - 1 : volta[centro + k - 1];
                var fim = x;
                var naIda = k + delta;
                while (x > 0 && x - naIda > 0 && a[x - 1] == b[x - naIda - 1]) x--;
                volta[centro + k] = x;
                if (!encontraNaIda && naIda >= idaDe && naIda <= idaAte && ida[centro + naIda] >= x)
                    return (inicioA + x, inicioB + x - naIda, inicioA + fim, inicioB + fim - naIda, recuou ? Passo.Esquerda : Passo.Cima);
            }
            while (voltaDe <= voltaAte && volta[centro + voltaDe] < 0) voltaDe += 2;
            while (voltaDe <= voltaAte && volta[centro + voltaAte] - voltaAte - delta < 0) voltaAte -= 2;
        }
        throw new InvalidOperationException("A ida e a volta sempre se encontram.");
    }

    /// <summary>
    /// Diagonais da rodada d a partir das que sobraram na anterior: abre uma de cada lado, menos na ponta em que a vizinha
    /// de fora já saiu dos textos, porque a nova sairia também.
    /// </summary>
    (int De, int Ate) Faixa(int de, int ate, int d)
    {
        if (d > 0) (de, ate) = (de == 1 - d ? -d : de + 1, ate == d - 1 ? d : ate - 1);
        if (de <= ate) Passos += (ate - de) / 2 + 1;
        return (de, ate);
    }

    List<Bloco> Juntar()
    {
        var blocos = new List<Bloco>();
        var (i, j) = (0, 0);
        while (i < _a.Length || j < _b.Length)
        {
            var (a, b) = (i, j);
            while (i < _a.Length && _mudouA[i]) i++;
            while (j < _b.Length && _mudouB[j]) j++;
            if (i > a || j > b) blocos.Add(new(a, i - a, b, j - b));
            (i, j) = (i + 1, j + 1);
        }
        return blocos;
    }
}
