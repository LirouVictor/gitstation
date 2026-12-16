using GitStation.App.Localizacao;
using GitStation.Core.Operacoes.Commit;

namespace GitStation.App.Modulos.OperacoesLote;

public sealed record ProjetoNoResumoDoCommit(string Projeto, int Arquivos, string? Motivo)
{
    public string Texto => Motivo is null
        ? $"{Projeto} · {Core.Plural.De(Arquivos, "Arquivos")}"
        : $"{Projeto} · {Motivo}";
}

/// <param name="Amend">Corrige o último commit: sem arquivos no escopo, muda só a mensagem (não é motivo para ficar de fora).</param>
public sealed record ResumoDoCommit(IReadOnlyList<ProjetoNoResumoDoCommit> Projetos, bool Amend = false)
{
    public string Total
    {
        get
        {
            if (Amend)
                return Projetos.Sum(p => p.Arquivos) is var total and > 0
                    ? Textos.Formatar("CommitResumoAmend", Core.Plural.De(total, "Arquivos")) : Textos.Ler("CommitResumoAmendSoMensagem");
            var incluidos = Projetos.Count(p => p.Arquivos > 0);
            var arquivos = Projetos.Sum(p => p.Arquivos);
            return Textos.Formatar("CommitResumoTotal",
                Textos.Formatar(incluidos == 1 ? "CommitResumoUmProjeto" : "CommitResumoProjetos", incluidos),
                Core.Plural.De(arquivos, "Arquivos"));
        }
    }

    internal static ResumoDoCommit De(IReadOnlyList<PreviaDeCommit> previa, OpcoesDeCommit opcoes, bool amend = false) =>
        new([.. previa.Select(projeto => ResumirProjeto(projeto, opcoes, amend))], amend);

    static ProjetoNoResumoDoCommit ResumirProjeto(PreviaDeCommit projeto, OpcoesDeCommit opcoes, bool amend)
    {
        if (amend) return new(projeto.Projeto.Nome, projeto.Arquivos.Count(opcoes.Inclui), null);
        if (projeto.Ignorado) return new(projeto.Projeto.Nome, 0, projeto.Situacao);
        if (projeto.PrecisaDeBranch && string.IsNullOrWhiteSpace(opcoes.NovaBranch))
            return new(projeto.Projeto.Nome, 0, Textos.Ler("CommitResumoSemBranch"));

        var arquivos = projeto.Arquivos.Count(opcoes.Inclui);
        var motivo = arquivos > 0 ? null : Textos.Ler(opcoes.SomenteStaging ? "CommitResumoSemStaging" : "CommitResumoSemArquivosNoEscopo");
        return new(projeto.Projeto.Nome, arquivos, motivo);
    }
}
