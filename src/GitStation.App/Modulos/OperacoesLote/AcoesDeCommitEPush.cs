using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.Diff;
using GitStation.App.Controles;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>Commit (ou amend do último commit) e Push: pergunta o que falta (mensagem, opções) mostrando a prévia por projeto e entrega ao coordenador.</summary>
public sealed class AcoesDeCommitEPush(
    AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, IServicoDeDialogos dialogos,
    SaidaDeOperacoes saida, CommitEmLote commit, AmendEmProjeto amend, PushEmLote push, JanelaDiff.Fabrica diff, AcoesEmArquivosLocais acoesNosArquivos)
{
    public Task CommitAsync() => acoes.Proteger(() => AbrirAsync(amendMarcado: false));

    /// <summary>Menu "Amend…" e paleta: a mesma tela de Commit do projeto, com a caixa de amend já marcada.</summary>
    public Task AmendAsync() => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
        var titulo = Textos.Ler("AmendCaixa");
        if (projetos.Marcados.Count != 1)
        {
            await dialogos.InformarAsync(titulo, Textos.Ler("AmendUmProjetoPorVez"));
            return;
        }
        var ultimo = await amend.PrepararAsync(projetos.Marcados[0]);
        if (ultimo.EhOk) await AbrirAsync(amendMarcado: true, ultimo);
        else await dialogos.InformarAsync(titulo, ultimo.Erro.ToString());
    });

    async Task AbrirAsync(bool amendMarcado, Resultado<PreviaDeAmend>? ultimoLido = null)
    {
        if (projetos.Marcados.Count == 0 || coordenador.EmAndamento) return;
        var marcados = projetos.Marcados.ToArray();
        var lendoUltimo = ultimoLido is { } lido ? Task.FromResult(lido) : marcados.Length == 1 ? amend.PrepararAsync(marcados[0]) : null;
        var previa = await commit.ListarAsync(marcados);
        var ultimo = lendoUltimo is null ? null : await lendoUltimo;
        if (!amendMarcado && previa.All(p => p.Ignorado || p.SemAlteracoes))
        {
            saida.Escrever(Textos.Ler("OperacaoCommitNenhumProjetoMarcadoTemAlteracoes"), TipoDeLinha.Aviso);
            await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, Aviso("Commit", Textos.Ler("OperacaoNenhumProjetoMarcadoTemAlteracoesPara"), previa.Select(LinhaDoCommit)));
            return;
        }

        var ticket = SugestaoDeTicket.DasBranches(previa.Where(p => !p.Ignorado).Select(p => p.Branch));
        var campos = new List<CampoDeFormulario>
        {
            new CampoInformacao("previa", Textos.Ler("Projetos"), [.. previa.Select(p =>
                p.Ignorado ? LinhaDoCommit(p) : $"{p.Projeto.Nome} · {(p.Branch.Length == 0 ? Textos.Ler("OperacaoSemBranchAtual") : p.Branch)}")]),
            new CampoTexto("mensagem", Textos.Ler("MensagemCommit"), ticket ?? "", VariasLinhas: true, Obrigatorio: true,
                Dica: Textos.Ler("OperacaoAPrimeiraLinhaEOResumo")),
            CampoDoAmend(ultimo, amendMarcado),
        };
        campos.Add(CampoDaBranch(previa.Any(p => p.PrecisaDeBranch)));
        var somenteStaging = Textos.Ler("DiffSomenteStaging");
        var todos = Textos.Ler("OperacaoIncluirArquivosNovos");
        IReadOnlyList<AlvoDeArquivoLocal> selecionados = [];
        IReadOnlyList<GitStation.Core.Diff.ArquivoAlterado> DoProjeto(string repo) =>
            [.. selecionados.Where(a => a.Repositorio == repo).Select(a => a.Arquivo)];
        var padrao = new OpcoesDeCommit("");
        var incluirNovos = padrao with { IncluirNovos = true };
        var staging = padrao with { SomenteStaging = true };
        OpcoesDeCommit Escopo(string escolha) => escolha == somenteStaging ? staging : escolha == todos ? incluirNovos : padrao;
        campos.AddRange(
        [
            new CampoOpcoes("escopo", Textos.Ler("OperacaoArquivosNoCommit"), [Textos.Ler("OperacaoTodosOsVersionados"), todos, somenteStaging]),
            .. CamposDeEnvioDoCommit(),
            new CampoArquivosLocais(ArquivosDaPrevia(previa),
                async () => ArquivosDaPrevia(previa = await commit.ListarAsync(marcados)),
                (dona, alvo, escolha) => diff.AbrirAsync(new(alvo.Repositorio, alvo.Arquivo.Caminho), dona, modal: true,
                    escopoInicial: escolha == somenteStaging ? GitStation.Core.Diff.EscopoDoDiff.Staging : GitStation.Core.Diff.EscopoDoDiff.Todas),
                acoesNosArquivos, "escopo", (alvo, escolha) => Escopo(escolha).Inclui(alvo.Arquivo), escolha => escolha != somenteStaging,
                (escolha, branch, comAmend) => ResumoDoCommit.De(
                    [.. previa.Select(p => p with { Arquivos = DoProjeto(p.Projeto.Caminho) })],
                    Escopo(escolha) with { NovaBranch = branch }, comAmend), itens => selecionados = itens),
        ]);
        var pedido = new PedidoDeFormulario(Textos.Ler("CommitEmLoteTitulo"), Textos.Ler("OperacaoAMesmaMensagemSeraUsadaEm"),
            campos, Textos.Ler("CommitEmLoteConfirmar"), Altura: 740);
        if (await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is not RespostaDeFormulario r) return;
        var escopo = Escopo(r.Texto("escopo")) with { Selecao = previa.ToDictionary(p => p.Projeto.Caminho, p => DoProjeto(p.Projeto.Caminho)) };
        var (push, publicar) = (r.Caixa("push"), r.Caixa("push") && r.Caixa("publicar"));
        if (r.Caixa("amend") && ultimo is { EhOk: true })
            await acoes.Rodar(amend, new OpcoesDeAmend(ultimo.Valor, r.Texto("mensagem"), escopo.IncluirNovos, escopo.SomenteStaging, push, publicar) { Selecao = escopo.Selecao });
        else
            await acoes.Rodar(commit, escopo with { Mensagem = r.Texto("mensagem"), Push = push, PublicarNova = publicar, NovaBranch = r.Texto("branch") });
    }

    internal static CampoTexto CampoDaBranch(bool detached) =>
        new("branch", Textos.Ler("OperacaoNomeDaNovaBranch"), Obrigatorio: true,
            AtivarCom: Textos.Ler("OperacaoNovaBranch"), Dica: Textos.Ler("CommitNovaBranchDica"),
            Aviso: detached ? Textos.Ler("CommitDetachedSemNovaBranch") : "");

    /// <summary>Habilitada só com um projeto marcado e um commit para corrigir; senão a dica diz por quê.</summary>
    internal static CampoAmend CampoDoAmend(Resultado<PreviaDeAmend>? ultimo, bool marcado)
    {
        var rotulo = Textos.Ler("AmendCaixa");
        if (ultimo is null) return new(rotulo, Textos.Ler("AmendUmProjetoPorVez"), null);
        if (!ultimo.EhOk) return new(rotulo, ultimo.Erro.Causa, null);
        var commit = ultimo.Valor;
        return new(rotulo, Textos.Formatar("AmendUltimoCommit", commit.Resumo), new ModoAmend(commit.Mensagem, rotulo,
            Textos.Formatar("AmendDescricao", commit.Projeto.Nome, commit.Branch), Textos.Ler("Amend"),
            commit.Publicado ? Core.Localizacao.Mensagens.Ler("AmendJaNoRemoto") : null,
            commit.Publicado ? ["push", "publicar"] : null, Textos.Ler("AmendBloqueiaPush")), marcado);
    }

    internal static CampoCaixa[] CamposDeEnvioDoCommit() =>
    [
        new("push", Textos.Ler("OperacaoFazerPushEmSeguida")),
        new("publicar", Textos.Ler("OperacaoPublicarBranchNovaNoOrigin"), DependeDe: "push"),
    ];

    static AlvoDeArquivoLocal[] ArquivosDaPrevia(IReadOnlyList<PreviaDeCommit> previa) =>
        [.. previa.SelectMany(p => p.Arquivos.Select(a => new AlvoDeArquivoLocal(p.Projeto.Caminho, a)))];

    public Task PushAsync() => acoes.Proteger(async () =>
    {
        if (projetos.Marcados.Count == 0 || coordenador.EmAndamento) return;
        saida.Escrever(Textos.Ler("OperacaoPushConsultandoOOriginDosProjetos"), TipoDeLinha.Fraco);
        var previa = await push.ListarAsync(projetos.Marcados);
        if (await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, PedidoDePush(previa)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(push, new OpcoesDePush(r.Caixa("forcar"), r.Caixa("publicar"), previa));
    });

    internal static PedidoDeFormulario PedidoDePush(IReadOnlyList<PreviaDePush> previa) =>
        new("Push", Textos.Ler("OperacaoConfiraABranchEAPonta"),
        [
            new CampoPreviaDePush(previa),
            new CampoCaixa("publicar", Textos.Ler("OperacaoPublicarBranchesNovasNoOrigin")),
            new CampoCaixa("forcar", Textos.Ler("OperacaoForcarComForceWithLease"), Ajuda: Textos.Ler("OperacaoUseAposRebaseOuAmendO")),
        ], "Push");

    static PedidoDeFormulario Aviso(string titulo, string texto, IEnumerable<string> linhas) =>
        new(titulo, texto, [new CampoInformacao("linhas", Textos.Ler("Projetos"), [.. linhas])], Textos.Ler("Fechar"), Altura: 420);

    static string LinhaDoCommit(PreviaDeCommit p) =>
        p.Ignorado ? Textos.Formatar("CommitPreviaIgnorado", p.Projeto.Nome, p.Situacao)
        : p.SemAlteracoes ? Textos.Formatar("CommitPreviaSemAlteracoes", p.Projeto.Nome, p.Branch)
        : p.PrecisaDeBranch ? Textos.Formatar(p.Arquivos.Count == 1 ? "CommitPreviaSemBranchUno" : "CommitPreviaSemBranchVarios", p.Projeto.Nome, p.Arquivos.Count)
        : Textos.Formatar("CommitPreviaContagem", p.Projeto.Nome, p.Branch,
            Textos.Formatar(p.Versionados == 1 ? "CommitPreviaVersionado" : "CommitPreviaVersionados", p.Versionados),
            Textos.Formatar(p.NaoVersionados == 1 ? "CommitPreviaNovo" : "CommitPreviaNovos", p.NaoVersionados));
}
