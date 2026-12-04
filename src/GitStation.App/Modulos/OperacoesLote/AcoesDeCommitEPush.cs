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
            saida.Escrever("Commit: nenhum projeto marcado tem alterações para commitar.", TipoDeLinha.Aviso);
            await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, Aviso("Commit", "Nenhum projeto marcado tem alterações para commitar.", previa.Select(LinhaDoCommit)));
            return;
        }

        var ticket = SugestaoDeTicket.DasBranches(previa.Where(p => !p.Ignorado).Select(p => p.Branch));
        var campos = new List<CampoDeFormulario>
        {
            new CampoInformacao("previa", "Projetos", [.. previa.Select(p =>
                p.Ignorado ? LinhaDoCommit(p) : $"{p.Projeto.Nome} · {(p.Branch.Length == 0 ? "sem branch atual" : p.Branch)}")]),
            new CampoTexto("mensagem", "Mensagem do commit", ticket ?? "", VariasLinhas: true, Obrigatorio: true,
                Dica: "A primeira linha é o resumo; deixe uma linha em branco antes do corpo."),
        };
        if (previa.Any(p => p.PrecisaDeBranch))
            campos.Add(new CampoTexto("branch", "Criar branch nos projetos sem branch", "",
                Aviso: "Se este campo ficar vazio, os projetos em detached HEAD serão ignorados."));
        const string somenteStaging = "Somente staging";
        const string todos = "Incluir arquivos novos";
        var padrao = new OpcoesDeCommit("");
        var incluirNovos = padrao with { IncluirNovos = true };
        var staging = padrao with { SomenteStaging = true };
        OpcoesDeCommit Escopo(string escolha) => escolha == somenteStaging ? staging : escolha == todos ? incluirNovos : padrao;
        campos.AddRange(
        [
            new CampoOpcoes("escopo", "Arquivos no commit", ["Todos os versionados", todos, somenteStaging]),
            .. CamposDeEnvioDoCommit(),
            new CampoArquivosLocais(ArquivosDaPrevia(previa),
                async () => ArquivosDaPrevia(await commit.ListarAsync(marcados)),
                (dona, alvo, escolha) => diff.AbrirAsync(new(alvo.Repositorio, alvo.Arquivo.Caminho), dona, modal: true,
                    escopoInicial: escolha == somenteStaging ? GitStation.Core.Diff.EscopoDoDiff.Staging : GitStation.Core.Diff.EscopoDoDiff.Todas),
                acoesNosArquivos, "escopo", (alvo, escolha) => Escopo(escolha).Inclui(alvo.Arquivo), escolha => escolha != somenteStaging),
        ]);
        var pedido = new PedidoDeFormulario("Commit", "A mesma mensagem será usada em cada projeto marcado.",
            campos, "Commit", Altura: 740);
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
        new("push", "Fazer push em seguida"),
        new("publicar", "Publicar branch nova no origin", DependeDe: "push"),
    ];

    static AlvoDeArquivoLocal[] ArquivosDaPrevia(IReadOnlyList<PreviaDeCommit> previa) =>
        [.. previa.SelectMany(p => p.Arquivos.Select(a => new AlvoDeArquivoLocal(p.Projeto.Caminho, a)))];

    public Task PushAsync() => acoes.Proteger(async () =>
    {
        if (projetos.Marcados.Count == 0 || coordenador.EmAndamento) return;
        saida.Escrever("Push: consultando o origin dos projetos marcados…", TipoDeLinha.Fraco);
        var previa = await push.ListarAsync(projetos.Marcados);
        if (await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, PedidoDePush(previa)) is not RespostaDeFormulario r) return;
        await acoes.Rodar(push, new OpcoesDePush(r.Caixa("forcar"), r.Caixa("publicar"), previa));
    });

    internal static PedidoDeFormulario PedidoDePush(IReadOnlyList<PreviaDePush> previa) =>
        new("Push", "Confira a branch e a ponta atual de cada destino no origin.",
        [
            new CampoPreviaDePush(previa),
            new CampoCaixa("publicar", "Publicar branches novas no origin"),
            new CampoCaixa("forcar", "Forçar com --force-with-lease", Ajuda: "Use após rebase ou amend. O push forçado pede confirmação."),
        ], "Push");

    static PedidoDeFormulario Aviso(string titulo, string texto, IEnumerable<string> linhas) =>
        new(titulo, texto, [new CampoInformacao("linhas", "Projetos", [.. linhas])], "Fechar", Altura: 420);

    static string LinhaDoCommit(PreviaDeCommit p) =>
        p.Ignorado ? $"{p.Projeto.Nome}: ignorado - {p.Situacao}"
        : p.SemAlteracoes ? $"{p.Projeto.Nome} ({p.Branch}): sem alterações"
        : p.PrecisaDeBranch ? $"{p.Projeto.Nome}: sem branch atual · {Core.Plural.De(p.Arquivos.Count, "arquivo")}"
        : $"{p.Projeto.Nome} ({p.Branch}): {Core.Plural.De(p.Versionados, "versionado")}, {Core.Plural.De(p.NaoVersionados, "novo")}";
}
