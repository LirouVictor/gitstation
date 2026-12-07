using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Checkout;
using GitStation.Core.Operacoes.DefinirOrigin;
using GitStation.Core.Operacoes.Diagnostico;
using GitStation.Core.Operacoes.Status;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Operacoes.Tags;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>Diagnóstico (divergência, arquivos alterados) e Ferramentas (tag em massa, branch de todos, não enviados, Git Doctor, vários remotos, copiar).</summary>
public sealed class AcoesDeFerramentas(
    AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, SaidaDeOperacoes saida, SugestoesDeBranches sugestoes,
    DivergenciaEmLote divergencia, ArquivosAlteradosEmLote arquivos, CommitsNaoEnviadosEmLote naoEnviados, TagEmMassaEmLote tag, CheckoutEmLote checkout,
    GitDoctorEmLote doctor, PushMultiRemotoEmLote pushMulti, CopiaDosMarcados copia, DefinirOriginEmLote definirOrigin, StatusEmLote status,
    AtualizarTagsEmLote tagsDivergentes, JanelaDiff.Fabrica diff)
{
    static string[] NomesDasFerramentas =>
    [
        Textos.Ler("ComandoCriarTagEmMassa"), Textos.Ler("ComandoMudarABranchDeTODOSOsProjetos"), Textos.Ler("ComandoCommitsNaoEnviados"), Textos.Ler("ComandoGitDoctorDescartarAlteracoesLocais"),
        Textos.Ler("ComandoPushEmVariosRemotos"), Textos.Ler("FerrCopiarDosMarcados"), Textos.Ler("ComandoDefinirOOriginDaBranchSemUpstream"),
        Textos.Ler("ComandoAtualizarTagsDivergentes"),
    ];

    bool Livre => projetos.Marcados.Count > 0 && !coordenador.EmAndamento;

    Task<object?> Perguntar(PedidoDeFormulario pedido) => janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido);

    public Task DiagnosticoAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (await Perguntar(new(Textos.Ler("FerrDiagnostico"), Textos.Ler("FerrSoLeitura"),
        [
            new CampoCaixa("diverg", Textos.Ler("FerrDivergencia"), true),
            new CampoCaixa("fetch", Textos.Ler("FerrFetchAntes"), true),
            new CampoCaixa("arqs", Textos.Ler("FerrArquivosAlterados"), true),
            new CampoTexto("filtro", Textos.Ler("FerrFiltrarArquivos")),
        ], Textos.Ler("FerrDiagnosticar"), Altura: 440)) is not RespostaDeFormulario r) return;

        var linhas = new List<LinhaDeRelatorio>();
        if (r.Caixa("diverg")) linhas.AddRange(await ConsultarAsync(divergencia, new OpcoesDeDivergencia(r.Caixa("fetch"))));
        if (r.Caixa("arqs")) linhas.AddRange(await ConsultarAsync(arquivos, new OpcoesDeArquivosAlterados(r.Texto("filtro"))));
        await MostrarComDiffAsync(Textos.Ler("FerrDiagnostico"), linhas);
    });

    async Task MostrarComDiffAsync(string titulo, IReadOnlyList<LinhaDeRelatorio> linhas)
    {
        var clicaveis = linhas.Where(l => l.Detalhe?.Arquivo is not null || l.Detalhe?.Hash is not null).ToArray();
        foreach (var linha in linhas) saida.Escrever(linha.Texto, TipoDeLinha.Normal);
        var campos = new List<CampoDeFormulario> { new CampoInformacao("resumo", Textos.Ler("FerrResultado"), [.. linhas.Except(clicaveis).Select(l => l.Texto)]) };
        if (clicaveis.Length > 0)
            campos.Add(new CampoInformacao("diff", Textos.Ler("FerrArquivosECommits"), [.. clicaveis.Select(l => $"{l.Projeto?.Nome} · {l.Texto.Trim()}")],
                (dona, indice) =>
                {
                    if (indice < 0 || indice >= clicaveis.Length || clicaveis[indice] is not { Projeto: { } projeto, Detalhe: { } item }) return;
                    diff.AbrirAsync(item.Hash is { } hash ? new(projeto.Caminho, Revisoes: new(hash)) : new(projeto.Caminho, item.Arquivo!), dona, modal: true).SemEsperar();
                }));
        await Perguntar(new(titulo, Textos.Ler("FerrTambemNaSaida"), campos, Textos.Ler("Fechar"), Largura: 800, Altura: 640));
    }

    public Task FerramentasAsync() => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
        if (await Perguntar(new(Textos.Ler("FerrFerramentas"), Textos.Ler("FerrEscolha"),
            [new CampoOpcoes("ferramenta", Textos.Ler("FerrFerramenta"), NomesDasFerramentas)], Textos.Ler("FerrAbrir"), Altura: 300)) is not RespostaDeFormulario r) return;

        var ferramenta = Array.IndexOf(NomesDasFerramentas, r.Texto("ferramenta"));
        var tarefa = ferramenta switch
        {
            0 => TagAsync(),
            1 => MudarBranchDeTodosAsync(),
            2 => NaoEnviadosAsync(),
            3 => GitDoctorAsync(),
            4 => PushMultiAsync(),
            5 => CopiarAsync(),
            6 => DefinirOriginAsync(),
            7 => TagsDivergentesAsync(),
            _ => Task.CompletedTask,
        };
        await tarefa;
    });

    public Task StatusAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        await MostrarComDiffAsync(Textos.Ler("FerrStatusDosProjetos"), await ConsultarAsync(status, new OpcoesDeStatus()));
    });

    public Task DefinirOriginAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (await Perguntar(new(Textos.Ler("FerrDefinirOrigin"), Textos.Ler("FerrDefinirOriginTexto"),
            [new CampoCaixa("publicar", Textos.Ler("FerrPublicarNoOrigin"), true)], Textos.Ler("VerPrevia"), Altura: 320)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(definirOrigin, new OpcoesDeDefinirOrigin(r.Caixa("publicar")));
    });

    public Task TagAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (await Perguntar(new(Textos.Ler("ComandoCriarTagEmMassa"), Textos.Ler("FerrTagTexto"),
        [
            new CampoTexto("nome", Textos.Ler("FerrNomeDaTag"), Obrigatorio: true),
            new CampoTexto("mensagem", Textos.Ler("FerrMensagemTag")),
            new CampoTexto("de", Textos.Ler("FerrAPartirDe")),
            new CampoCaixa("enviar", Textos.Ler("FerrEnviarAoOrigin"), true),
        ], Textos.Ler("FerrCriarTag"), Altura: 460)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(tag, new OpcoesDeTag(r.Texto("nome"), r.Texto("mensagem"), r.Texto("de"), r.Caixa("enviar")));
    });

    /// <summary>Lista as tags locais que apontam para outro commit que a do origin; atualiza só as marcadas, com backup local.</summary>
    public Task TagsDivergentesAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        saida.Escrever(Textos.Ler("FerrProcurandoTags"), TipoDeLinha.Fraco);
        var previa = await tagsDivergentes.ListarAsync(projetos.Marcados);
        foreach (var aviso in previa.Avisos) saida.Escrever(aviso, TipoDeLinha.Aviso);
        if (previa.Itens.Count == 0)
        {
            await Perguntar(new(Textos.Ler("ComandoAtualizarTagsDivergentes"), Textos.Ler("FerrNenhumaTagDivergente"),
                [new CampoInformacao("avisos", Textos.Ler("OperacaoAvisos"), previa.Avisos)], Textos.Ler("Fechar"), Altura: 340));
            return;
        }

        var campos = new List<CampoDeFormulario>();
        if (previa.Avisos.Count > 0) campos.Add(new CampoInformacao("avisos", Textos.Ler("OperacaoAvisos"), previa.Avisos));
        campos.Add(new CampoLista("tags", Textos.Ler("FerrTagsDivergentesLista"),
            [.. previa.Itens.Select(i => new ItemMarcavel(i.Chave, string.Join("\n", i.Tag.Lados.Select(l => "    " + l).Prepend($"{i.Projeto.Nome}: {i.Tag.Nome}")), true))]));
        campos.Add(new CampoCaixa("enviarBackup", Textos.Ler("OperacaoEnviarBackupAoOrigin"), Ajuda: Textos.Ler("FerrTagsBackupAjuda")));
        if (await Perguntar(new(Textos.Ler("ComandoAtualizarTagsDivergentes"), Textos.Ler("FerrTagsDivergentesTexto"), campos,
            Textos.Ler("FerrAtualizarMarcadas"), Largura: 820, Altura: 600)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(tagsDivergentes, new OpcoesDeAtualizarTags(previa.Itens, r.Lista("tags"), r.Caixa("enviarBackup")));
    });

    public Task MudarBranchDeTodosAsync() => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento || projetos.Todos.Count == 0) return;
        var bases = await sugestoes.BasesAsync(projetos.Todos);
        if (await Perguntar(new(Textos.Ler("FerrMudarDeTodos"), Textos.Formatar("FerrMudarDeTodosTexto", projetos.Todos.Count),
        [
            new CampoEscolha("branch", Textos.Ler("InterfaceBranchOuTag"), bases),
            new CampoCaixa("stash", Textos.Ler("FerrAutoStash"), true),
        ], Textos.Ler("FerrMudarDeBranch"), Altura: 400)) is not RespostaDeFormulario r || r.Texto("branch").Length == 0) return;
        await acoes.Rodar(checkout, new OpcoesDeCheckout(r.Texto("branch"), r.Caixa("stash"), TodosOsProjetos: true));
    });

    public Task NaoEnviadosAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        await MostrarAsync(Textos.Ler("ComandoCommitsNaoEnviados"), [.. (await ConsultarAsync(naoEnviados, new OpcoesDeNaoEnviados())).Select(l => l.Texto)]);
    });

    public Task GitDoctorAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (await Perguntar(new("Git Doctor", Textos.Ler("FerrGitDoctorTexto"),
        [
            new CampoCaixa("reset", Textos.Ler("FerrDescartarVersionados"), true),
            new CampoCaixa("clean", Textos.Ler("FerrApagarNovos")),
            new CampoCaixa("stash", Textos.Ler("FerrStashSeguranca"), true),
        ], Textos.Ler("Continuar"), Altura: 400)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(doctor, new OpcoesDoGitDoctor(r.Caixa("reset"), r.Caixa("clean"), r.Caixa("stash")));
    });

    public Task PushMultiAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        if (await Perguntar(new(Textos.Ler("ComandoPushEmVariosRemotos"), Textos.Ler("FerrPushMultiTexto"),
        [
            new CampoTexto("remotes", Textos.Ler("FerrRemotes"), "origin", Obrigatorio: true),
            new CampoCaixa("tags", Textos.Ler("FerrEnviarTags")),
            new CampoCaixa("forcar", Textos.Ler("FerrForcar")),
        ], Textos.Ler("FerrEnviar"), Altura: 420)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(pushMulti, new OpcoesDePushMulti(Excluir.Separar(r.Texto("remotes")), r.Caixa("tags"), r.Caixa("forcar")));
    });

    public Task CopiarAsync() => acoes.Proteger(async () =>
    {
        if (!Livre) return;
        string[] tipos = [Textos.Ler("FerrBranchesAtuais"), Textos.Ler("FerrHashesDoHead"), Textos.Ler("FerrLinksPr"), Textos.Ler("FerrUrls")];
        if (await Perguntar(new(Textos.Ler("FerrCopiarDosMarcados"), Textos.Ler("FerrCopiarTexto"),
            [new CampoOpcoes("tipo", Textos.Ler("FerrOQueCopiar"), tipos)], Textos.Ler("Copiar"), Altura: 300)) is not RespostaDeFormulario r) return;

        var linhas = await copia.ColetarAsync((TipoDeCopia)Math.Max(0, Array.IndexOf(tipos, r.Texto("tipo"))), projetos.Marcados);
        var texto = string.Join(Environment.NewLine, linhas);
        var copiou = Application.Current.Dispatcher.Invoke(() => TentarCopiar(texto));
        saida.Escrever(copiou ? Textos.Formatar("FerrCopiado", Core.Plural.De(linhas.Count, "Linhas")) : Textos.Ler("FerrSemAreaDeTransferencia"), copiou ? TipoDeLinha.Ok : TipoDeLinha.Aviso);
        await MostrarAsync(Textos.Ler("FerrCopiarDosMarcados"), linhas);
    });

    static bool TentarCopiar(string texto)
    {
        try
        {
            Clipboard.SetText(texto);
            return true;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    // Roda uma operação só de leitura pelo coordenador e devolve as linhas "projeto: mensagem" com o detalhe de cada uma.
    sealed record LinhaDeRelatorio(string Texto, Projeto? Projeto = null, LinhaDeConsulta? Detalhe = null);

    async Task<IReadOnlyList<LinhaDeRelatorio>> ConsultarAsync<TOpcoes>(OperacaoEmLote<TOpcoes, ResultadoDeConsulta> operacao, TOpcoes opcoes)
    {
        var resultado = await coordenador.ExecutarAsync(operacao, opcoes);
        if (resultado is null || !resultado.EhOk) return [];

        var linhas = new List<LinhaDeRelatorio> { new($"== {operacao.Nome} ==") };
        foreach (var item in resultado.Valor.Itens)
        {
            linhas.Add(new($"{item.Projeto.Nome}: {item.Resultado.Mensagem}"));
            linhas.AddRange((item.Resultado.Dados?.Detalhes ?? []).Select(l => new LinhaDeRelatorio("    " + l.Texto, item.Projeto, l)));
        }

        return linhas;
    }

    async Task MostrarAsync(string titulo, IReadOnlyList<string> linhas)
    {
        foreach (var linha in linhas) saida.Escrever(linha, TipoDeLinha.Normal);
        await Perguntar(new(titulo, linhas.Count == 0 ? Textos.Ler("FerrNadaAMostrar") : Textos.Ler("FerrTambemEstaNaSaida"), [new CampoInformacao("l", Textos.Ler("FerrResultado"), linhas)], Textos.Ler("Fechar"), Largura: 760, Altura: 560));
    }

    static class Excluir
    {
        public static IReadOnlyList<string> Separar(string texto) =>
            [.. texto.Split([',', ';', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];
    }
}
