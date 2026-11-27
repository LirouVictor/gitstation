using System.Text;

namespace GitStation.Core.Diff;

public static class LeituraDoDiff
{
    public static string Descrever(VistaDiff vista, int indice)
    {
        if (vista.Blocos.Count == 0) return "Sem mudanças com os filtros atuais.";
        var bloco = vista.Blocos[indice];
        var texto = new StringBuilder().AppendLine(System.Globalization.CultureInfo.CurrentCulture, $"Mudança {indice + 1} de {vista.Blocos.Count}");
        if (bloco.Motivo is not null) texto.AppendLine(bloco.Motivo);
        Linhas(vista.Esq, bloco.ERow, bloco.ERows, "Removida");
        Linhas(vista.Dir, bloco.DRow, bloco.DRows, "Adicionada");
        return texto.ToString().TrimEnd('\r', '\n');

        void Linhas(IReadOnlyList<LinhaVista> linhas, int inicio, int quantidade, string tipo)
        {
            for (var i = inicio; i < inicio + quantidade; i++)
            {
                var l = linhas[i];
                texto.AppendLine(System.Globalization.CultureInfo.CurrentCulture, $"{tipo}, linha {l.Numero}. {(l.Texto.Length == 0 ? "Linha vazia." : l.Texto)}");
                if (l.Nota is not null) texto.AppendLine(l.Nota);
            }
        }
    }
}
