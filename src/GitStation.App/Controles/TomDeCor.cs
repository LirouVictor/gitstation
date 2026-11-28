using System.Windows;

namespace GitStation.App.Controles;

/// <summary>Cores semânticas que um controle pode assumir; cada uma é um pincel do tema.</summary>
public enum TomDeCor { Destaque, Neutro, Azul, Verde, Amarelo, Laranja, Vermelho, GrupoWeb, GrupoFw, GrupoApp, GrupoTc, Roxo }

public static class TonsDeCor
{
    /// <summary>O roxo é o do logo (<c>Tema.MarcaRoxo</c>): os temas não têm um roxo de estado próprio.</summary>
    public static string Chave(TomDeCor tom) => tom switch
    {
        TomDeCor.Neutro => "Tema.TextoFraco",
        TomDeCor.Roxo => "Tema.MarcaRoxo",
        _ => $"Tema.{tom}",
    };

    /// <summary>Liga a propriedade ao pincel do tom por referência dinâmica: acompanha a troca de tema.</summary>
    public static void Ligar(FrameworkElement elemento, DependencyProperty cor, TomDeCor tom) =>
        elemento.SetResourceReference(cor, Chave(tom));
}
