using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Textos e etiquetas de uma operação terminada, iguais na faixa da Saída e na Atividade da lateral.</summary>
public static class ApresentacaoDaAtividade
{
    /// <summary>"2 ok", "1 aviso", "1 erro": só as que têm contagem, nas cores do resultado.</summary>
    public static IReadOnlyList<EtiquetaVisual> Etiquetas(RegistroDeAtividade registro)
    {
        List<EtiquetaVisual> etiquetas = [];
        if (registro.Oks > 0) etiquetas.Add(new(Textos.Formatar("FaixaOk", registro.Oks), TomDeCor.Verde));
        if (registro.Avisos > 0) etiquetas.Add(new(registro.Avisos == 1 ? Textos.Ler("FaixaUmAviso") : Textos.Formatar("FaixaAvisos", registro.Avisos), TomDeCor.Amarelo));
        if (registro.Erros > 0) etiquetas.Add(new(registro.Erros == 1 ? Textos.Ler("FaixaUmErro") : Textos.Formatar("FaixaErros", registro.Erros), TomDeCor.Vermelho));
        return etiquetas;
    }

    /// <summary>"Fetch em 3 projetos".</summary>
    public static string Titulo(RegistroDeAtividade registro) => registro.Projetos == 1
        ? Textos.Formatar("AtividadeEmUmProjeto", registro.Operacao)
        : Textos.Formatar("AtividadeEmProjetos", registro.Operacao, registro.Projetos);

    /// <summary>"2 ok · 1 aviso · há 4 min".</summary>
    public static string Detalhe(RegistroDeAtividade registro, DateTimeOffset agora) =>
        string.Join(" · ", Etiquetas(registro).Select(e => e.Texto).Append(DataRelativa.Texto(registro.Quando, agora)));
}
