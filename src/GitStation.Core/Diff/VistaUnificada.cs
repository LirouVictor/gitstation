namespace GitStation.Core.Diff;

public sealed record LinhaUnificada(string Texto, int Esquerda, int Direita, LinhaVista Origem);

public static class VistaUnificada
{
    public static List<LinhaUnificada> Montar(VistaDiff vista)
    {
        var linhas = new List<LinhaUnificada>();
        var posicao = 0;
        void Contexto(int ate)
        {
            while (posicao < ate)
            {
                var d = vista.Dir[posicao];
                linhas.Add(new("  " + d.Texto, vista.Esq[posicao].Numero, d.Numero, d));
                posicao++;
            }
        }
        foreach (var bloco in vista.Blocos)
        {
            Contexto(bloco.DRow);
            for (var i = 0; i < bloco.ERows; i++)
            {
                var e = vista.Esq[bloco.ERow + i];
                linhas.Add(new("- " + e.Texto, e.Numero, 0, e));
            }
            for (var i = 0; i < bloco.DRows; i++)
            {
                var d = vista.Dir[bloco.DRow + i];
                linhas.Add(new("+ " + d.Texto, 0, d.Numero, d));
            }
            posicao += Math.Max(bloco.ERows, bloco.DRows);
        }
        Contexto(vista.Dir.Count);
        return linhas;
    }
}
