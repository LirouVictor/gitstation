using GitStation.App.Controles;
using GitStation.App.Localizacao;
using System.Globalization;
using GitStation.Core.Historico;
using GitStation.Core.Localizacao;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Textos e etiquetas de uma operação terminada: a faixa da Saída e o título do Log do lote.</summary>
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

    // Operações que não têm pílula própria e aparecem com a da família (as de branch vão com a pílula Branch).
    static readonly (string Chave, string Pilula)[] Familias =
    [
        ("PullRebaseNome", "Pull"), ("SyncNome", Core.Operacoes.Sync.SyncEmLote.NomeDaAcao), ("AmendNome", "Commit"), ("StashPopNome", "Stash"),
        ("LimpezaNome", "Branch"), ("CriarBranchNome", "Branch"), ("ExcluirNome", "Branch"), ("RenomearNome", "Branch"),
        ("MesclarNome", "Branch"), ("RevertNome", "Branch"),
    ];

    static readonly CultureInfo[] Idiomas = [CultureInfo.GetCultureInfo("pt-BR"), CultureInfo.GetCultureInfo("en")];

    /// <summary>
    /// Ícone e tom da operação, os mesmos da pílula da barra de ações (Fetch azul, Commit verde, Push na cor principal…). O nome
    /// gravado no histórico pode estar no outro idioma, por isso compara com os dois. Sem pílula, ícone neutro.
    /// </summary>
    public static (Wpf.Ui.Controls.SymbolRegular Icone, TomDeCor Tom) Aparencia(string operacao)
    {
        var nome = operacao == "Rebase" ? "Branch" : operacao;
        foreach (var (chave, pilula) in Familias)
            if (Idiomas.Any(c => string.Equals(Mensagens.LerEm(chave, c), operacao, StringComparison.OrdinalIgnoreCase))) nome = pilula;
        var definicao = BarraDeAcoesViewModel.Definicoes.FirstOrDefault(d => string.Equals(d.Texto, nome, StringComparison.OrdinalIgnoreCase)
            || string.Equals(d.Rotulo, nome, StringComparison.OrdinalIgnoreCase));
        return definicao is null || definicao.Tom == TomDeCor.Neutro
            ? (Wpf.Ui.Controls.SymbolRegular.Wrench24, TomDeCor.Neutro)
            : (FabricaDeComandos.Icone(definicao.Icone), definicao.Tom);
    }

    /// <summary>"Fetch em 3 projetos".</summary>
    public static string Titulo(RegistroDeAtividade registro) => registro.Projetos == 1
        ? Textos.Formatar("AtividadeEmUmProjeto", registro.Operacao)
        : Textos.Formatar("AtividadeEmProjetos", registro.Operacao, registro.Projetos);
}
