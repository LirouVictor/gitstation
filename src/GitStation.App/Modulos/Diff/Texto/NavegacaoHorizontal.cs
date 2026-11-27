using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Texto;

internal static class NavegacaoHorizontal
{
    public static double Revelar(VistaDiff vista, BlocoVista bloco, double atual, double largura, double caractere)
    {
        if (largura <= 0 || caractere <= 0) return atual;
        var esquerda = Faixa(vista.Esq, bloco.ERow, bloco.ERows);
        var direita = Faixa(vista.Dir, bloco.DRow, bloco.DRows);
        if ((direita ?? esquerda) is not { } alvo) return atual;

        if (esquerda is { } e && direita is { } d)
        {
            var inicio = Math.Min(e.Inicio, d.Inicio);
            var fim = Math.Max(e.Fim, d.Fim);
            if ((fim - inicio) * caractere <= largura) alvo = (inicio, fim);
        }

        var x = alvo.Inicio * caractere;
        var fimX = alvo.Fim * caractere;
        if (x >= atual && fimX <= atual + largura) return atual;
        return Math.Max(0, x - (largura * 0.2));
    }

    static (int Inicio, int Fim)? Faixa(IReadOnlyList<LinhaVista> linhas, int inicio, int total)
    {
        for (var i = inicio; i < inicio + total; i++)
        {
            var linha = linhas[i];
            var trecho = linha.Palavras.Count == 0 ? default : linha.Palavras[0];
            if (trecho.Tamanho > 0)
                return (PainelTexto.ColunaVisual(linha.Texto.AsSpan(0, trecho.Inicio)),
                    PainelTexto.ColunaVisual(linha.Texto.AsSpan(0, trecho.Inicio + trecho.Tamanho)));
        }
        return null;
    }
}
