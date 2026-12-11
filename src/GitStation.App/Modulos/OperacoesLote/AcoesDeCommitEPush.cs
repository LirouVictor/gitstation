using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.Diff;
using GitStation.App.Controles;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>Commit e Push: pergunta o que falta (mensagem, opções) mostrando a prévia por projeto e entrega ao coordenador.</summary>
public sealed class AcoesDeCommitEPush(
    AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, SaidaDeOperacoes saida,
    CommitEmLote commit, PushEmLote push, JanelaDiff.Fabrica diff, AcoesEmArquivosLocais acoesNosArquivos)
{
    public Task CommitAsync() => acoes.Proteger(async () =>
    {
        if (projetos.Marcados.Count == 0 || coordenador.EmAndamento) return;
        var marcados = projetos.Marcados.ToArray();
        var previa = await commit.ListarAsync(marcados);
        if (previa.All(p => p.Ignorado || p.SemAlteracoes))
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
        };
        if (previa.Any(p => p.PrecisaDeBranch))
            campos.Add(new CampoTexto("branch", Textos.Ler("OperacaoCriarBranchNosProjetosSemBranch"), "",
                Aviso: Textos.Ler("OperacaoSeEsteCampoFicarVazioOs")));
        var somenteStaging = Textos.Ler("DiffSomenteStaging");
        var todos = Textos.Ler("OperacaoIncluirArquivosNovos");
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
                (escolha, branch) => ResumoDoCommit.De(previa, Escopo(escolha) with { NovaBranch = branch })),
        ]);
        var pedido = new PedidoDeFormulario(Textos.Ler("CommitEmLoteTitulo"), Textos.Ler("OperacaoAMesmaMensagemSeraUsadaEm"),
            campos, Textos.Ler("CommitEmLoteConfirmar"), Altura: 740);
        if (await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is not RespostaDeFormulario r) return;
        await acoes.Rodar(commit, Escopo(r.Texto("escopo")) with
        {
            Mensagem = r.Texto("mensagem"),
            Push = r.Caixa("push"),
            PublicarNova = r.Caixa("push") && r.Caixa("publicar"),
            NovaBranch = r.Texto("branch"),
        });
    });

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
