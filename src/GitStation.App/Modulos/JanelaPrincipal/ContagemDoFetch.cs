using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>O que o cartão Fetch automático mostra: "próximo em N min" e quanto do intervalo já passou (o anel).</summary>
public readonly record struct ContagemDoFetch(string Texto, double Fracao)
{
    /// <param name="proximo">Próximo disparo do temporizador; nulo com o fetch automático desligado.</param>
    public static ContagemDoFetch Calcular(bool ligado, bool buscando, DateTimeOffset? proximo, DateTimeOffset agora, TimeSpan intervalo)
    {
        if (!ligado || proximo is not { } quando) return new(Textos.Ler("FetchDesligado"), 0);
        if (buscando) return new(Textos.Ler("FetchBuscando"), 1);
        var falta = quando - agora;
        if (falta < TimeSpan.Zero) falta = TimeSpan.Zero;
        var fracao = intervalo <= TimeSpan.Zero ? 0 : Math.Clamp(1 - (falta / intervalo), 0, 1);
        var texto = falta < TimeSpan.FromMinutes(1)
            ? Textos.Ler("FetchProximoEmMenosDeUm")
            : Textos.Formatar("FetchProximoEm", (int)Math.Ceiling(falta.TotalMinutes));
        return new(texto, fracao);
    }
}
