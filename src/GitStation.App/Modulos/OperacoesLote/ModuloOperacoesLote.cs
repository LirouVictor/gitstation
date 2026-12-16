using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Comandos;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>Registra no catálogo os comandos das operações em lote (as pílulas, o menu e a paleta leem a mesma lista).</summary>
public sealed class ComandosDeLoteModulo(AcoesDeCommitEPush commitEPush, AcoesDeBranch branch, AcoesDeManutencao manutencao, AcoesDeFerramentas ferramentas,
    AcoesDeEdicaoGit edicao, CoordenadorDeOperacoes coordenador, IProjetos projetos) : IModulo
{
    public string Nome => "OperacoesEmLote";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        bool PodeOperar() => !coordenador.EmAndamento && projetos.Marcados.Count > 0;

        void Git(string id, string texto, Func<Task> acao, string icone, string grupo = "Git") =>
            catalogo.Adicionar(new Comando(id, texto, _ => acao(), grupo, icone, Habilitado: PodeOperar));

        Git("git.commit", Textos.Ler("ComandoCommitNosProjetosMarcados"), commitEPush.CommitAsync, "Checkmark");
        Git("git.amend", Textos.Ler("ComandoAmend"), commitEPush.AmendAsync, "Edit");
        Git("git.remotos", Textos.Ler("GerenciarRemotos"), edicao.RemotosAsync, "Link");
        Git(Modulos.Patch.JanelaAplicarPatch.IdDoComando, Textos.Ler("ComandoAplicarPatch"), edicao.AplicarPatchAsync, "ClipboardPaste");
        Git("git.push", Textos.Ler("ComandoPushDosProjetosMarcados"), commitEPush.PushAsync, "ArrowUpload");
        Git("git.branch-criar", Textos.Ler("ComandoCriarBranch"), branch.CriarAsync, "BranchFork", "Branch");
        Git("git.branch-renomear", Textos.Ler("ComandoRenomearBranch"), () => branch.RenomearAsync(), "Rename", "Branch");
        Git("git.branch-excluir", Textos.Ler("ComandoExcluirBranchesOuTags"), () => branch.ExcluirAsync(), "Delete", "Branch");
        Git("git.rebase", Textos.Ler("ComandoRebaseSobreUmaBranch"), branch.RebaseAsync, "ArrowRepeatAll", "Branch");
        Git("git.revert", Textos.Ler("ReverterCommit"), edicao.RevertAsync, "ArrowUndo", "Branch");
        Git("git.merge", Textos.Ler("ComandoMesclarBranchLocal"), () => branch.MergeAsync(), "Merge", "Branch");
        Git("git.limpeza", Textos.Ler("ComandoLimpezaDeBranchesMescladasEInativas"), manutencao.LimpezaAsync, "Broom", "Branch");
        Git("git.desfazer-commit", Textos.Ler("ComandoDesfazerOUltimoCommit"), manutencao.DesfazerAsync, "ArrowUndo", "Mais");
        Git("git.buscar-commit", Textos.Ler("ComandoBuscarCommitNosProjetos"), manutencao.BuscarAsync, "Search", "Mais");
        Git("mais.diagnostico", Textos.Ler("ComandoDiagnosticoDivergenciaEArquivosAlterados"), ferramentas.DiagnosticoAsync, "Stethoscope", "Mais");
        Git("mais.ferramentas", Textos.Ler("ComandoFerramentasTagEmMassaGitDoctorRemotos"), ferramentas.FerramentasAsync, "Wrench", "Mais");
        Git("ferramentas.tag-em-massa", Textos.Ler("ComandoCriarTagEmMassa"), ferramentas.TagAsync, "Tag", "Ferramentas");
        Git("ferramentas.tags-divergentes", Textos.Ler("ComandoAtualizarTagsDivergentes"), ferramentas.TagsDivergentesAsync, "Tag", "Ferramentas");
        Git("ferramentas.branch-de-todos", Textos.Ler("ComandoMudarABranchDeTODOSOsProjetos"), ferramentas.MudarBranchDeTodosAsync, "BranchFork", "Ferramentas");
        Git("ferramentas.nao-enviados", Textos.Ler("ComandoCommitsNaoEnviados"), ferramentas.NaoEnviadosAsync, "ArrowUpload", "Ferramentas");
        Git("ferramentas.git-doctor", Textos.Ler("ComandoGitDoctorDescartarAlteracoesLocais"), ferramentas.GitDoctorAsync, "Wrench", "Ferramentas");
        Git("ferramentas.push-multi", Textos.Ler("ComandoPushEmVariosRemotos"), ferramentas.PushMultiAsync, "ArrowUpload", "Ferramentas");
        Git("git.status", Textos.Ler("ComandoStatusDosProjetosMarcados"), ferramentas.StatusAsync, "DocumentBulletList", "Mais");
        Git("ferramentas.definir-origin", Textos.Ler("ComandoDefinirOOriginDaBranchSemUpstream"), ferramentas.DefinirOriginAsync, "Link", "Ferramentas");
        Git("ferramentas.copiar", Textos.Ler("ComandoCopiarDosMarcadosBranchesHashesPRURL"), ferramentas.CopiarAsync, "Copy", "Ferramentas");
    }
}

public static class ModuloOperacoesLoteExtensions
{
    /// <summary>Uma linha em <c>ComposicaoDoApp</c>: registra as ações, o módulo de comandos e as janelas do módulo.</summary>
    public static IServiceCollection AddModuloOperacoesLote(this IServiceCollection servicos)
    {
        servicos.AddSingleton<AcoesDeCommitEPush>();
        servicos.AddSingleton<AcoesDeEdicaoGit>();
        servicos.AddSingleton<AcoesDeBranch>();
        servicos.AddSingleton<AcoesDeReset>();
        servicos.AddSingleton<AcoesDeManutencao>();
        servicos.AddSingleton<AcoesDeFerramentas>();
        servicos.AddSingleton<RoteiroDeOperacoesLote>();
        servicos.AddModulo<ComandosDeLoteModulo>();
        servicos.AddJanela<JanelaDeFormulario>(JanelaDeFormulario.Id);
        servicos.AddJanela<JanelaResultadosDaBuscaDeCommit>(JanelaResultadosDaBuscaDeCommit.Id);
        return servicos;
    }
}
