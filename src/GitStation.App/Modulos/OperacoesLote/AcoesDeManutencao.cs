using GitStation.App.Localizacao;
using System.Globalization;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.BuscarCommit;
using GitStation.Core.Operacoes.DesfazerCommit;
using GitStation.Core.Operacoes.Limpeza;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>Limpeza de branches, Desfazer commit, e Buscar commit.</summary>
public sealed class AcoesDeManutencao(
    AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos, SaidaDeOperacoes saida,
    SugestoesDeBranches sugestoes, LimpezaEmLote limpeza, DesfazerCommitEmLote desfazer, BuscarCommitEmLote buscar, JanelaDiff.Fabrica diff)
{
    bool Livre => projetos.Marcados.Count > 0 && !coordenador.EmAndamento;

    Task<object?> Perguntar(PedidoDeFormulario pedido) => janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido);

    public Task LimpezaAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var bases = await sugestoes.BasesAsync(projetos.Marcados);
        if (await Perguntar(new(Textos.Ler("OperacaoLimpezaDeBranches"), Textos.Ler("OperacaoAchaBranchesJaMescladasNaBase"),
        [
            new CampoEscolha("base", Textos.Ler("OperacaoBaseVazioBranchPadraoDoOrigin"), bases),
            new CampoCaixa("mescladas", Textos.Ler("OperacaoBranchesJaMescladasNaBase"), true),
            new CampoCaixa("inativas", Textos.Ler("OperacaoBranchesInativasSemCommitsHaN")),
            new CampoTexto("dias", Textos.Ler("ManutDiasInatividade"), "90"),
            new CampoCaixa("local", Textos.Ler("ManutNesteComputador"), true),
            new CampoCaixa("remoto", Textos.Ler("ManutNoOrigin")),
            new CampoCaixa("enviarBackup", Textos.Ler("OperacaoEnviarBackupAoOrigin"), Ajuda: Textos.Ler("OperacaoEnviarBackupAoOriginAjuda"), DependeDe: "remoto"),
        ], Textos.Ler("VerPrevia"), Altura: 620)) is not RespostaDeFormulario r) return;

        var dias = int.TryParse(r.Texto("dias"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d > 0 ? d : 90;
        var opcoes = new OpcoesDeLimpeza(r.Texto("base"), r.Caixa("mescladas"), r.Caixa("inativas"), dias, r.Caixa("local"), r.Caixa("remoto")) { EnviarBackup = r.Caixa("remoto") && r.Caixa("enviarBackup") };
        saida.Escrever(Textos.Ler("ManutProcurando"), TipoDeLinha.Fraco);
        var previa = await limpeza.ListarAsync(projetos.Marcados, opcoes);
        foreach (var aviso in previa.Avisos) saida.Escrever(aviso, TipoDeLinha.Aviso);
        if (previa.Itens.Count == 0)
        {
            await Perguntar(new(Textos.Ler("OperacaoLimpezaDeBranches"), Textos.Ler("OperacaoNenhumaBranchEncontradaComEssesCriterios"), [new CampoInformacao("avisos", Textos.Ler("OperacaoAvisos"), previa.Avisos)], Textos.Ler("Fechar"), Altura: 340));
            return;
        }

        await ExecutarLimpezaAsync(opcoes, previa);
    });

    /// <summary>
    /// Linha "Branches para limpar" da lateral: a mesma prévia da limpeza, só com upstream apagado e backups antigos, nos
    /// projetos que têm o que limpar (marcados ou não). Só neste computador; o backup das apagadas fica local.
    /// </summary>
    public Task LimparSobrasAsync(IReadOnlyList<Projeto> alvo) => acoes.Proteger(async () =>
    {
        if (alvo.Count == 0 || coordenador.EmAndamento) return;
        var opcoes = new OpcoesDeLimpeza(Mescladas: false) { UpstreamSumiu = true, BackupsAntigos = true, Alvo = alvo };
        saida.Escrever(Textos.Ler("ManutProcurando"), TipoDeLinha.Fraco);
        var previa = await limpeza.ListarAsync(alvo, opcoes);
        foreach (var aviso in previa.Avisos) saida.Escrever(aviso, TipoDeLinha.Aviso);
        if (previa.Itens.Count == 0)
        {
            await Perguntar(new(Textos.Ler("OperacaoLimpezaDeBranches"), Textos.Ler("OperacaoNenhumaBranchEncontradaComEssesCriterios"), [new CampoInformacao("avisos", Textos.Ler("OperacaoAvisos"), previa.Avisos)], Textos.Ler("Fechar"), Altura: 340));
            return;
        }

        await ExecutarLimpezaAsync(opcoes, previa, Textos.Ler("BranchesParaLimparLista"));
    });

    public Task DesfazerAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        var previa = await desfazer.ListarAsync(projetos.Marcados);
        var enviados = previa.Where(p => p.Erro.Length == 0 && p.Enviado).ToList();
        var linhas = previa.Select(p => p.Erro.Length > 0 ? Textos.Formatar("ManutIgnorado", p.Projeto.Nome, p.Erro)
            : $"{p.Projeto.Nome} ({p.Branch}): {p.Curto} \"{p.Assunto}\" - {p.Autor}, {p.Data}" + (p.Aviso.Length > 0 ? $" [{p.Aviso}]" : "")).ToList();
        if (previa.All(p => p.Erro.Length > 0))
        {
            await Perguntar(new(Textos.Ler("OperacaoDesfazerUltimoCommit"), Textos.Ler("OperacaoNenhumProjetoMarcadoPodeTerO"), [new CampoInformacao("l", Textos.Ler("Projetos"), linhas)], Textos.Ler("Fechar"), Altura: 400));
            return;
        }

        var campos = new List<CampoDeFormulario> { new CampoInformacao("l", Textos.Ler("ManutUltimoCommit"), linhas, (dona, indice) =>
        {
            if (indice >= 0 && indice < previa.Count && previa[indice].Sha.Length > 0)
                AbrirDiff(dona, previa[indice].Projeto.Caminho, previa[indice].Sha);
        }) };
        if (enviados.Count > 0)
            campos.Add(new CampoLista("enviados", Textos.Ler("OperacaoCommitsQueJAEstaoNoOrigin"),
                [.. enviados.Select(p => new ItemMarcavel(p.Projeto.Caminho, $"{p.Projeto.Nome}: {p.Curto}", false))]));
        campos.Add(new CampoCaixa("mixed", Textos.Ler("OperacaoTirarAsAlteracoesDaStagingReset")));
        if (await Perguntar(new(Textos.Ler("OperacaoDesfazerUltimoCommit"), Textos.Ler("OperacaoResetHEAD1OCodigoFica"), campos, Textos.Ler("ConflitoDesfazer"), Altura: 580)) is not RespostaDeFormulario r) return;

        var esperados = previa.Where(p => p.Erro.Length == 0).ToDictionary(p => p.Projeto.Caminho, p => p.Sha);
        await acoes.Rodar(desfazer, new OpcoesDeDesfazer(r.Caixa("mixed"), r.Lista("enviados").ToHashSet(StringComparer.OrdinalIgnoreCase), esperados));
    });

    public Task BuscarAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (await Perguntar(new(Textos.Ler("OperacaoBuscarCommit"), Textos.Ler("ManutBuscarTexto"),
        [
            new CampoTexto("termo", Textos.Ler("ManutHashOuTrecho"), Obrigatorio: true),
            new CampoCaixa("fetch", Textos.Ler("BuscaCommitFetch"), Ajuda: Textos.Ler("BuscaCommitFetchAjuda")),
        ], Textos.Ler("InterfaceBuscar"), Altura: 360)) is not RespostaDeFormulario r) return;

        var termo = r.Texto("termo");
        var atualizar = r.Caixa("fetch");
        var resultado = await coordenador.ExecutarAsync(buscar, new OpcoesDeBuscaDeCommit(termo, atualizar));
        if (resultado is null || !resultado.EhOk) return;

        var achados = resultado.Valor.Itens.Where(i => i.Resultado.Dados is not null)
            .SelectMany(i => i.Resultado.Dados!.Achados.Select(a => new LinhaDaBuscaDeCommit(i.Projeto, a))).ToArray();
        foreach (var linha in achados)
            saida.Escrever($"{linha.Projeto.Nome}: {linha.Commit.Curto} {linha.Commit.Data} {linha.Commit.Autor} - {linha.Commit.Assunto}  [{linha.Branches}]");
        var avisos = resultado.Valor.Itens.Where(i => i.Resultado.Situacao != Situacao.Ok)
            .Select(i => $"{i.Projeto.Nome}: {i.Resultado.Mensagem}");
        var pendencias = avisos.Concat(resultado.Valor.NaoExecutados.Select(p => Textos.Formatar("BuscaCommitNaoExecutado", p)));
        await janelas.AbrirDialogoAsync(JanelaResultadosDaBuscaDeCommit.Id,
            new ResultadosDaBuscaDeCommit(termo, atualizar, achados, [.. pendencias]));
    });

    void AbrirDiff(Window dona, string repo, string hash)
    {
        diff.AbrirAsync(new(repo, Revisoes: new(hash)), dona, modal: true).SemEsperar();
    }

    async Task ExecutarLimpezaAsync(OpcoesDeLimpeza opcoes, PreviaDeLimpeza previa, string? rotuloDaLista = null)
    {
        var campos = new List<CampoDeFormulario>();
        if (previa.Avisos.Count > 0) campos.Add(new CampoInformacao("avisos", Textos.Ler("OperacaoAvisos"), previa.Avisos));
        campos.Add(new CampoLista("itens", rotuloDaLista ?? Textos.Ler("OperacaoBranchesEncontradasMescladasVemMarcadasAs"),
            [.. previa.Itens.Select(i => new ItemMarcavel(i.Chave, $"{i.Projeto.Nome}: {i.Alvo.Nome} - {i.Motivo} ({i.Autor}, {i.Ultimo:d})", i.MarcarPadrao))]));
        campos.Add(new CampoCaixa("backup", Textos.Ler("OperacaoFazerBackupDasQueNaoEstao"), true));
        if (await Perguntar(new(Textos.Ler("OperacaoLimpezaDeBranches"), Textos.Ler("OperacaoMarqueOQueDeveSerExcluido"), campos, Textos.Ler("OperacaoExcluirMarcadas"), Largura: 760, Altura: 640)) is not RespostaDeFormulario r) return;

        var selecionadas = r.Lista("itens");
        var final = opcoes with { Selecionadas = selecionadas, Backup = r.Caixa("backup"), Previa = previa.Itens };
        if (!final.Backup)
        {
            if (!await dialogos.ConfirmarAsync(new Previa(Textos.Ler("OperacaoExcluirSemBackup"), Textos.Ler("OperacaoAsBranchesNaoMescladasSeraoApagadas"), [Core.Plural.De(selecionadas.Count, "Branches")]) { Destrutiva = true })) return;
            final = final with { ConfirmouExtra = true };
        }

        await acoes.Rodar(limpeza, final);
    }
}
