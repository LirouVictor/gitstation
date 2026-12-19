using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.ComDevelop;
using GitStation.Core.Operacoes.CriarBranch;
using GitStation.Core.Operacoes.Excluir;
using GitStation.Core.Operacoes.Rebase;
using GitStation.Core.Operacoes.Renomear;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>Nova branch, Renomear, Excluir, Rebase e Merge: pergunta o que falta e entrega ao coordenador.</summary>
public sealed class AcoesDeBranch(
    AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos,
    SugestoesDeBranches sugestoes, CriarBranchEmLote criar, RenomearBranchEmLote renomear, ExcluirEmLote excluir, RebaseEmLote rebase, ComDevelopEmLote merge)
{
    bool Livre => projetos.Marcados.Count > 0 && !coordenador.EmAndamento;

    Task<object?> Perguntar(PedidoDeFormulario pedido) => janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido);

    public Task CriarAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var bases = await sugestoes.BasesAsync(projetos.Marcados);
        if (await Perguntar(FormularioDeCriacao(bases)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(criar, new OpcoesDeCriarBranch(r.Texto("nome"), r.Texto("base"), r.Caixa("publicar"), r.Caixa("force")));
    });

    internal static PedidoDeFormulario FormularioDeCriacao(IReadOnlyList<string> bases) =>
        new(Textos.Ler("OperacaoNovaBranch"), Textos.Ler("OperacaoCriaABranchEmCadaProjeto"),
        [
            new CampoTexto("nome", Textos.Ler("OperacaoNomeDaNovaBranch"), Obrigatorio: true),
            new CampoEscolha("base", Textos.Ler("OperacaoCriarAPartirDeVazioCommit"), bases),
            new CampoCaixa("force", Textos.Ler("OperacaoSobrescreverBranchLocal")),
            new CampoCaixa("publicar", Textos.Ler("OperacaoPublicarNoOriginPushU")),
        ], Textos.Ler("OperacaoCriar"), Altura: 460);

    /// <param name="atual">Já escolhida (botão direito na tela de branches); vazio = o usuário escolhe.</param>
    public Task RenomearAsync(string? atual = null) => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var locais = await sugestoes.LocaisAsync(projetos.Marcados);
        if (await Perguntar(new(Textos.Ler("ComandoRenomearBranch"), Textos.Ler("OperacaoRenomeiaABranchEmCadaProjeto"),
        [
            new CampoEscolha("atual", Textos.Ler("OperacaoNomeAtualVazioABranchAtual"), locais, atual ?? ""),
            new CampoTexto("novo", Textos.Ler("OperacaoNomeNovo"), Obrigatorio: true),
            new CampoCaixa("origin", Textos.Ler("OperacaoRenomearTambemNoOriginPublicaO")),
        ], Textos.Ler("OperacaoRenomear"), Altura: 430)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(renomear, new OpcoesDeRenomear(r.Texto("novo"), r.Texto("atual"), r.Caixa("origin")));
    });

    /// <summary>
    /// Digita o nome com as sugestões aparecendo embaixo (como no checkout) e cada escolha vira um chip, para excluir várias
    /// de uma vez. Antes era um campo de texto livre, sem sugestão nenhuma.
    /// </summary>
    public Task ExcluirAsync(IReadOnlyList<string>? escolhidas = null) => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var bases = await sugestoes.BasesAsync(projetos.Marcados);
        if (await Perguntar(new(Textos.Ler("ComandoExcluirBranchesOuTags"), Textos.Ler("OperacaoDigiteONomeEEscolhaNas"),
        [
            new CampoVarios("nomes", Textos.Ler("OperacaoBranchesOuTags"), bases, escolhidas ?? [], Textos.Ler("OperacaoBranchOriginBranchOuTag")),
            new CampoCaixa("local", Textos.Ler("OperacaoExcluirNesteComputadorLocal"), true),
            new CampoCaixa("remoto", Textos.Ler("OperacaoExcluirTambemNoOriginRemoto")),
            new CampoCaixa("backup", Textos.Ler("OperacaoCriarBackupBackupNomeDataAntes"), true),
            new CampoCaixa("enviarBackup", Textos.Ler("OperacaoEnviarBackupAoOrigin"), Ajuda: Textos.Ler("OperacaoEnviarBackupAoOriginAjuda"), DependeDe: "backup"),
        ], Textos.Ler("VerPrevia"), Altura: 520)) is not RespostaDeFormulario r) return;

        var nomes = r.Lista("nomes").SelectMany(ExcluirEmLote.SepararNomes).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (nomes.Count == 0)
        {
            await dialogos.InformarAsync(Textos.Ler("ComandoExcluirBranchesOuTags"), Textos.Ler("OperacaoEscolhaAoMenosUmaBranchOu"));
            return;
        }

        var opcoes = new OpcoesDeExclusao(nomes, r.Caixa("local"), r.Caixa("remoto"), r.Caixa("backup")) { EnviarBackup = r.Caixa("backup") && r.Caixa("enviarBackup") };
        if (ExcluirEmLote.ExigeConfirmacaoExtra(opcoes))
        {
            var motivo = opcoes.Backup ? Textos.Ler("OperacaoHaBranchSensivelMainMasterDevelop") : Textos.Ler("OperacaoAExclusaoSeraFeitaSEMBackup");
            if (!await dialogos.ConfirmarAsync(new Previa(Textos.Ler("OperacaoConfirmacaoReforcada"), motivo + Textos.Ler("OperacaoExcluirMesmoAssim"), [.. opcoes.Nomes]) { Destrutiva = true })) return;
            opcoes = opcoes with { ConfirmouExtra = true };
        }

        await acoes.Rodar(excluir, opcoes);
    });

    public Task RebaseAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var bases = await sugestoes.BasesAsync(projetos.Marcados, incluirTags: false);
        if (await Perguntar(new("Rebase", Textos.Ler("OperacaoReescreveOHistoricoDaBranchAtual"),
        [
            new CampoEscolha("base", Textos.Ler("OperacaoRebaseSobre"), bases, "develop"),
        ], "Rebase", Altura: 330)) is not RespostaDeFormulario r || r.Texto("base").Length == 0) return;
        await acoes.Rodar(rebase, new OpcoesDeRebase(r.Texto("base")));
    });

    /// <param name="branch">Já escolhida (botão direito na tela de branches); vazio = o usuário escolhe.</param>
    public Task MergeAsync(string? branch = null) => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (projetos.Marcados.Count != 1)
        {
            await dialogos.InformarAsync("Merge", Textos.Ler("SelecioneProjeto"));
            return;
        }

        var locais = await sugestoes.LocaisAsync(projetos.Marcados);
        if (await Perguntar(new(Textos.Ler("OperacaoMesclarBranch"), Textos.Ler("OperacaoMesclaUmaBranchLocalNaBranch"),
        [
            new CampoEscolha("base", Textos.Ler("OperacaoBranchLocalAMesclarNaAtual"), locais, branch ?? ""),
            new CampoCaixa("stash", Textos.Ler("OperacaoGuardarAlteracoesLocaisEmStashE")),
        ], Textos.Ler("OperacaoMesclar"), Altura: 360)) is not RespostaDeFormulario r || r.Texto("base").Length == 0) return;
        await acoes.Rodar(merge, new OpcoesDeComDevelop(r.Texto("base"), r.Caixa("stash"), AtualizarDoOrigin: false));
    });
}
