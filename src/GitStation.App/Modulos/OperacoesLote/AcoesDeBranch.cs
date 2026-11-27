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

/// <summary>Nova branch, Renomear, Excluir, Rebase, Revert e Merge: pergunta o que falta e entrega ao coordenador.</summary>
public sealed class AcoesDeBranch(
    AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos,
    SugestoesDeBranches sugestoes, CriarBranchEmLote criar, RenomearBranchEmLote renomear, ExcluirEmLote excluir, RebaseEmLote rebase, ComDevelopEmLote merge, GitStation.Core.Operacoes.Revert.RevertEmProjeto revert)
{
    bool Livre => projetos.Marcados.Count > 0 && !coordenador.EmAndamento;

    Task<object?> Perguntar(PedidoDeFormulario pedido) => janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido);

    public Task CriarAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var bases = await sugestoes.BasesAsync(projetos.Marcados);
        if (await Perguntar(new("Nova branch", "Cria a branch em cada projeto marcado, sem acompanhar a base.",
        [
            new CampoTexto("nome", "Nome da nova branch", Obrigatorio: true),
            new CampoEscolha("base", "Criar a partir de (vazio = commit atual; origin, depois local, depois tag)", bases),
            new CampoCaixa("publicar", "Publicar no origin (push -u)"),
        ], "Criar", Altura: 430)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(criar, new OpcoesDeCriarBranch(r.Texto("nome"), r.Texto("base"), r.Caixa("publicar")));
    });

    /// <param name="atual">Já escolhida (botão direito na tela de branches); vazio = o usuário escolhe.</param>
    public Task RenomearAsync(string? atual = null) => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var locais = await sugestoes.LocaisAsync(projetos.Marcados);
        if (await Perguntar(new("Renomear branch", "Renomeia a branch em cada projeto marcado.",
        [
            new CampoEscolha("atual", "Nome atual (vazio = a branch atual de cada projeto)", locais, atual ?? ""),
            new CampoTexto("novo", "Nome novo", Obrigatorio: true),
            new CampoCaixa("origin", "Renomear também no origin (publica o novo, apaga o antigo, ajusta o upstream)"),
        ], "Renomear", Altura: 430)) is not RespostaDeFormulario r) return;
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
        if (await Perguntar(new("Excluir branches ou tags", "Digite o nome e escolha nas sugestões; Enter adiciona. Dá para juntar várias.",
        [
            new CampoVarios("nomes", "Branches ou tags", bases, escolhidas ?? [], "Branch, origin/branch ou tag"),
            new CampoCaixa("local", "Excluir neste computador (local)", true),
            new CampoCaixa("remoto", "Excluir também no origin (remoto)"),
            new CampoCaixa("backup", "Criar backup (backup/<nome>-<data>) antes de apagar", true),
        ], "Ver prévia", Altura: 460)) is not RespostaDeFormulario r) return;

        var nomes = r.Lista("nomes").SelectMany(ExcluirEmLote.SepararNomes).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (nomes.Count == 0)
        {
            await dialogos.InformarAsync("Excluir branches ou tags", "Escolha ao menos uma branch ou tag.");
            return;
        }

        var opcoes = new OpcoesDeExclusao(nomes, r.Caixa("local"), r.Caixa("remoto"), r.Caixa("backup"));
        if (ExcluirEmLote.ExigeConfirmacaoExtra(opcoes))
        {
            var motivo = opcoes.Backup ? "Há branch sensível (main, master, develop ou release*) na lista." : "A exclusão será feita SEM backup.";
            if (!await dialogos.ConfirmarAsync(new Previa("Confirmação reforçada", motivo + " Excluir mesmo assim?", [.. opcoes.Nomes]))) return;
            opcoes = opcoes with { ConfirmouExtra = true };
        }

        await acoes.Rodar(excluir, opcoes);
    });

    public Task RebaseAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var bases = await sugestoes.BasesAsync(projetos.Marcados);
        if (await Perguntar(new("Rebase", "Reescreve o histórico da branch atual de cada projeto sobre a base escolhida (alterações locais vão para o stash e voltam).",
        [
            new CampoEscolha("base", "Rebase sobre", bases, "develop"),
        ], "Rebase", Altura: 330)) is not RespostaDeFormulario r || r.Texto("base").Length == 0) return;
        await acoes.Rodar(rebase, new OpcoesDeRebase(r.Texto("base")));
    });

    public Task RevertAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (projetos.Marcados.Count != 1)
        {
            await dialogos.InformarAsync("Reverter commit", "Selecione um único projeto.");
            return;
        }

        if (await Perguntar(new("Reverter commit", "Informe o commit a reverter na branch atual.",
            [new CampoTexto("commit", "Hash do commit", Obrigatorio: true)], "Ver prévia")) is not RespostaDeFormulario r) return;
        await acoes.Rodar(revert, r.Texto("commit").Trim());
    });

    /// <param name="branch">Já escolhida (botão direito na tela de branches); vazio = o usuário escolhe.</param>
    public Task MergeAsync(string? branch = null) => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (projetos.Marcados.Count != 1)
        {
            await dialogos.InformarAsync("Merge", "Selecione um único projeto.");
            return;
        }

        var locais = await sugestoes.LocaisAsync(projetos.Marcados);
        if (await Perguntar(new("Mesclar branch", "Mescla uma branch local na branch atual.",
        [
            new CampoEscolha("base", "Branch local a mesclar na atual", locais, branch ?? ""),
            new CampoCaixa("stash", "Guardar alterações locais em stash e devolver no fim"),
        ], "Mesclar", Altura: 360)) is not RespostaDeFormulario r || r.Texto("base").Length == 0) return;
        await acoes.Rodar(merge, new OpcoesDeComDevelop(r.Texto("base"), r.Caixa("stash"), AtualizarDoOrigin: false));
    });
}
