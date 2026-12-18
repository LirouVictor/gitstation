using System.Windows;
using System.Windows.Media;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Tema;
using GitStation.Core.Operacoes;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;

namespace GitStation.App.Galeria;

/// <summary>
/// Parte da <c>--galeria-principal</c>: liga as opções de layout da tela de projetos (barra flutuante, grupos e Saída em faixa),
/// registra operações de exemplo na Atividade e captura nos dois temas, com a busca única e o painel Atividade, que são
/// fixos. No fim, volta as opções ao que eram.
/// </summary>
public sealed class RoteiroDoLayoutOpcional(IServicoDeTema tema, IPreferenciasDeAparencia preferencias, JanelaPrincipalViewModel modelo, AtividadeDaSessao atividade)
{
    readonly List<string> _verificacoes = [];

    public async Task<IReadOnlyList<string>> ExecutarAsync(JanelaPrincipal janela, Action<string> salvar, Func<int, Task> esperar)
    {
        var antes = preferencias.Valor;
        atividade.Registrar(Resumo("Pull", oks: 3, avisos: 0, erros: 0));
        atividade.Registrar(Resumo("Push", oks: 1, avisos: 0, erros: 1));
        atividade.Registrar(Resumo("Fetch", oks: 2, avisos: 1, erros: 0));
        try
        {
            preferencias.Alterar(p => p with { BarraDeAcoesFlutuante = true, AgruparProjetosPorGrupo = true, SaidaEmFaixa = true });
            foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro })
            {
                tema.Trocar(id, animar: false);
                var web = modelo.BarraLateral.Grupos.First(g => g.Id == "WEB");
                if (!web.Completo) modelo.BarraLateral.AlternarGrupo(web, somar: false);
                modelo.AtualizarTempos();
                await esperar(700);
                Conferir($"{id}: barra flutuante visível com projetos marcados", janela.BarraFlutuante.Visibility == Visibility.Visible);
                Conferir($"{id}: barra flutuante numa linha só (modo {janela.BarraDeAcoes.Modo})", janela.BarraDeAcoes.Modo != Controles.ModoDaBarra.Linhas);
                Conferir($"{id}: grade agrupada", janela.Grade.Items.Groups is { Count: > 1 });
                Conferir($"{id}: Saída em faixa recolhida", modelo.Saida is { EmFaixa: true, Recolhida: true });
                Conferir($"{id}: linhas detalhadas, a coluna Projeto cabe o nome ({janela.ColunaProjeto.ActualWidth:0} px, mínimo 165)",
                    janela.ColunaProjeto.ActualWidth >= 165);
                Conferir($"{id}: linhas detalhadas, a Situação cabe as etiquetas ({janela.ColunaSituacao.ActualWidth:0} px, mínimo 200)",
                    janela.ColunaSituacao.ActualWidth >= 200);
                Conferir($"{id}: véu da barra flutuante com a altura da folga ({janela.VeuDaBarraFlutuante.ActualHeight:0} px)",
                    janela.VeuDaBarraFlutuante.ActualHeight > 0 && Math.Abs(janela.VeuDaBarraFlutuante.ActualHeight - modelo.Saida.FolgaDaGrade) < 1);
                Conferir($"{id}: contorno arredondado acima da barra flutuante", ContornoDaGradeVisivel(janela));
                // Uma linha desmarcada selecionada, para conferir que ela não parece marcada na grade agrupada.
                janela.Grade.SelectedItem = janela.Grade.Items.OfType<ItemDeProjeto>().First(i => !i.Marcado);
                await esperar(200);
                salvar($"layout-opcional-{id}");
                janela.Grade.SelectedItem = null;
                await OrdemDosGruposAsync(janela, salvar, esperar, id);
                janela.AlternarBarra();
                await esperar(700);
                salvar($"layout-opcional-{id}-lateral-recolhida");
                janela.AlternarBarra();
                await esperar(700);
                modelo.BarraLateral.AlternarGrupo(web, somar: false);
                await esperar(300);
            }
            await BuscaUnicaAsync(janela, salvar, esperar, antes);
            await PainelDeAtividadeAsync(janela, salvar, esperar);
            await EsquecidosAsync(salvar, esperar);
            await LateralClaraAsync(janela, salvar, esperar);
            await RodapeEmJanelaEstreitaAsync(janela, salvar, esperar);
        }
        finally
        {
            preferencias.Alterar(_ => antes);
        }

        return _verificacoes;
    }

    static bool ContornoDaGradeVisivel(JanelaPrincipal janela)
    {
        var contorno = janela.ContornoDaGrade;
        var largura = contorno.ActualWidth;
        var altura = contorno.ActualHeight;
        return contorno is { IsVisible: true, IsHitTestVisible: false, Parent: System.Windows.Controls.Grid camadas }
            && ReferenceEquals(camadas.Children[camadas.Children.Count - 1], contorno)
            && camadas.Clip is RectangleGeometry recorte && recorte.Rect.Size == contorno.RenderSize
            && !recorte.FillContains(new Point(1, 1)) && !recorte.FillContains(new Point(largura - 1, 1))
            && !recorte.FillContains(new Point(1, altura - 1)) && !recorte.FillContains(new Point(largura - 1, altura - 1));
    }

    async Task RodapeEmJanelaEstreitaAsync(JanelaPrincipal janela, Action<string> salvar, Func<int, Task> esperar)
    {
        var largura = janela.Width;
        var emOperacao = modelo.EmOperacao;
        var temProximoProjeto = modelo.TemProximoProjeto;
        try
        {
            janela.Width = janela.MinWidth;
            await esperar(400);
            Conferir("rodapé estreito: status, SSH e origem dos projetos mantêm espaço em uma linha",
                janela.MensagemDoRodape.ActualWidth > 100 && janela.SshDoRodape.ActualWidth > 24
                && janela.ProjetosDoRodape.ActualWidth > 24 && janela.AmbienteDoRodape.ActualHeight <= 22);
            salvar("rodape-janela-estreita");

            modelo.EmOperacao = true;
            modelo.TemProximoProjeto = true;
            await esperar(400);
            Conferir("rodapé em operação: status ocupa as duas colunas e metadados cedem espaço para os controles",
                System.Windows.Controls.Grid.GetColumnSpan(janela.StatusDoRodape) == 2
                && !janela.AmbienteDoRodape.IsVisible && janela.MensagemDoRodape.ActualWidth > 24);
            salvar("rodape-janela-estreita-em-operacao");
        }
        finally
        {
            modelo.EmOperacao = emOperacao;
            modelo.TemProximoProjeto = temProximoProjeto;
            janela.Width = largura;
        }
    }

    async Task LateralClaraAsync(JanelaPrincipal janela, Action<string> salvar, Func<int, Task> esperar)
    {
        tema.Trocar("grafite-claro", animar: false);
        preferencias.Alterar(p => p with { Barra = ModeloDaBarra.B, LateralClara = true });
        foreach (var estado in new[] { "expandida", "recolhida" })
        {
            await esperar(700);
            var divisoria = janela.DivisoriaDaLateral;
            Conferir($"lateral clara {estado}: divisória visível em toda a altura",
                divisoria.IsVisible && divisoria.ActualWidth == 1 && divisoria.ActualHeight == janela.Centro.ActualHeight
                && divisoria.Fill is SolidColorBrush borda && janela.Centro.Background is SolidColorBrush fundo
                && borda.Color != fundo.Color);
            salvar($"lateral-clara-{estado}");
            janela.AlternarBarra();
        }
        await esperar(700);
    }

    // Cartão Esquecidos de quem acumula: 9 projetos com stash (a lista para em 5, com "+4 mais") e recolhido, só o resumo.
    async Task EsquecidosAsync(Action<string> salvar, Func<int, Task> esperar)
    {
        var lateral = modelo.BarraLateral;
        var agora = DateTimeOffset.Now;
        lateral.AtualizarBranchesParaLimpar([(new Projeto("loja-web", @"C:\exemplo\loja-web"), new Core.Estado.BranchesSobrando(9, 3))]);
        lateral.AtualizarStashes([.. Enumerable.Range(1, 9).Select(i => (new Projeto($"servico-{i}", $@"C:\exemplo\servico-{i}"),
            new Core.Estado.StashesDoProjeto(i % 3 + 1, agora.AddDays(-i * 4))))], agora);
        foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro })
        {
            tema.Trocar(id, animar: false);
            lateral.EsquecidosRecolhidos = false;
            await esperar(400);
            Conferir($"{id}: Esquecidos mostra 5 stashes e \"{lateral.TextoDosOutrosStashes}\"", lateral.StashesVisiveis.Count == 5 && lateral.TemMaisStashes);
            salvar($"esquecidos-{id}-expandido");
            lateral.EsquecidosRecolhidos = true;
            await esperar(400);
            Conferir($"{id}: Esquecidos recolhido com o resumo \"{lateral.ResumoDosEsquecidos}\"", lateral.ResumoDosEsquecidos.Length > 0);
            salvar($"esquecidos-{id}-recolhido");
        }
        lateral.EsquecidosRecolhidos = false;
        lateral.AtualizarBranchesParaLimpar([]);
        lateral.AtualizarStashes([], agora);
    }

    async Task PainelDeAtividadeAsync(JanelaPrincipal janela, Action<string> salvar, Func<int, Task> esperar)
    {
        modelo.Grade.Busca = "loja";
        modelo.Saida.Abrir();
        var web = modelo.Grade.Visiveis.Single(i => i.Nome == "loja-web");
        web.ConsultaDePullRequest = new(new(128, new("https://github.com/exemplo/loja-web/pull/128"), false, ChecksDoPullRequest.Aprovados, "APPROVED"));
        atividade.Registrar(new ResumoDoLote<int>("Fetch",
        [
            Item("loja-core", ResultadoDoProjeto<int>.Ok(1, "Atualizado")),
            Item("loja-web", ResultadoDoProjeto<int>.Ok(1, "Já atualizado")),
            Item("loja-dados", ResultadoDoProjeto<int>.Aviso("Sem remoto configurado") with { Acao = AcaoDoResultado.ConfigurarRemoto }),
        ], false),
        [
            new(DateTime.Now, "> Fetch", TipoDeLinha.Comando),
            new(DateTime.Now, "[1/3] loja-core…", TipoDeLinha.Fraco),
            new(DateTime.Now, "[loja-core] > git fetch --all --prune", TipoDeLinha.Comando),
            new(DateTime.Now, "== Fetch: 2 ok, 1 com aviso, 0 com erro ==", TipoDeLinha.Titulo),
            new(DateTime.Now, "  ! loja-dados: Sem remoto configurado", TipoDeLinha.Aviso),
        ]);
        try
        {
            var painel = janela.DetalhesDaAtividade;
            foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro })
            {
                tema.Trocar(id, animar: false);
                painel.LimparFiltros();
                await esperar(600);
                Conferir($"{id}: todos os projetos exibe resultados de mais de um lote", painel.IsVisible && painel.Resultados.Items.Count > 3);
                salvar($"atividade-{id}");
                painel.Projetos.SelectedValue = @"C:\exemplo\loja-dados";
                painel.Filtro.SelectedIndex = 2;
                await esperar(200);
                Conferir($"{id}: filtro de avisos mantém só o repositório sem remoto", painel.Resultados.Items.Count == 1);
                salvar($"atividade-{id}-avisos");
                janela.VistaLog.IsChecked = true;
                await esperar(200);
                Conferir($"{id}: Abrir log mostra os detalhes do lote selecionado",
                    janela.PainelDoLogDoLote.IsVisible && !janela.PainelDaSaida.IsVisible && janela.LogDoLote.Document.Blocks.Count == 5);
                salvar($"atividade-log-{id}");
                janela.VistaAtividade.IsChecked = true;
                Conferir($"{id}: voltar do log mantém o lote e o filtro", painel.IsVisible && painel.Resultados.Items.Count == 1);
                painel.LimparFiltros();
                painel.Resultados.SelectedIndex = 3;
                janela.VistaLog.IsChecked = true;
                Conferir($"{id}: lote antigo sem log tem aviso próprio", janela.LogIndisponivel.IsVisible && !janela.LogDoLote.IsVisible);
                janela.VistaSaida.IsChecked = true;
                Conferir($"{id}: Saída ao vivo volta ao console da sessão", janela.PainelDaSaida.IsVisible && !janela.PainelDoLogDoLote.IsVisible);
                janela.VistaAtividade.IsChecked = true;
                painel.Resultados.SelectedIndex = 0;
            }
        }
        finally
        {
            web.ConsultaDePullRequest = null;
            modelo.Grade.Busca = "";
        }
    }

    // Busca única, com as opções desligadas e com o resto do layout opcional: campo no topo, lista de comandos e busca sem resultado.
    async Task BuscaUnicaAsync(JanelaPrincipal janela, Action<string> salvar, Func<int, Task> esperar, PreferenciasDeAparencia antes)
    {
        foreach (var junto in new[] { false, true })
        {
            preferencias.Alterar(_ => antes with { BarraDeAcoesFlutuante = junto, AgruparProjetosPorGrupo = junto, SaidaEmFaixa = junto });
            var sufixo = junto ? "-layout-opcional" : "";
            foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro })
            {
                tema.Trocar(id, animar: false);
                await esperar(600);
                Conferir($"{id}{sufixo}: busca única no topo", janela.BuscaUnica.IsVisible);
                Conferir($"{id}{sufixo}: Atualizar status ao lado da busca, só com o ícone", janela.AtualizarNaBuscaUnica is { IsVisible: true, Content: null });
                if (junto)
                    Conferir($"{id}{sufixo}: com a barra flutuante, a linha do título some", janela.Cabecalho.Visibility == Visibility.Collapsed);
                var fimDaArea = janela.AreaDeGrade.TranslatePoint(new Point(0, janela.AreaDeGrade.ActualHeight), janela).Y;
                var fimDoEspaco = janela.EspacoDaGrade.TranslatePoint(new Point(0, janela.EspacoDaGrade.ActualHeight), janela).Y;
                Conferir($"{id}{sufixo}: a Saída termina acima da barra de status ({fimDaArea:0} px, limite {fimDoEspaco:0} px)", fimDaArea <= fimDoEspaco + 0.5);
                salvar($"busca-unica-{id}{sufixo}");
                if (junto) continue;

                janela.BuscaUnica.Text = "fetch";
                await esperar(500);
                Conferir($"{id}: digitar abre a lista de comandos embaixo da busca", janela.Paleta is { Aberta: true, SoLista: true });
                salvar($"busca-unica-{id}-comandos");
                janela.BuscaUnica.Text = "zzz";
                await esperar(500);
                Conferir($"{id}: sem comando que bata, só a grade filtra", janela.Paleta is not { Aberta: true } && modelo.Grade.SemLinhas);
                salvar($"busca-unica-{id}-vazio");
                janela.BuscaUnica.Text = "";
                janela.AlternarBarra();
                await esperar(700);
                salvar($"busca-unica-{id}-lateral-recolhida");
                janela.AlternarBarra();
                await esperar(700);
            }
        }
    }

    // Ordem dos grupos: a linha de inserção do arraste (o quarto grupo indo para depois do primeiro) e as opções do menu.
    async Task OrdemDosGruposAsync(JanelaPrincipal janela, Action<string> salvar, Func<int, Task> esperar, string id)
    {
        var grupos = modelo.BarraLateral.Grupos;
        var (origem, alvo) = (grupos[3], grupos[0]);
        var linha = Controles.Visuais.Descendentes(janela.ListaDeGrupos).OfType<Controles.ItemClicavel>().First(i => i.DataContext == alvo);
        var ponto = linha.TranslatePoint(new Point(linha.ActualWidth / 2, linha.ActualHeight * 0.75), janela.ListaDeGrupos);
        var tirar = janela.MostrarDestinoDeExemplo(origem, ponto);
        Conferir($"{id}: arrastar {origem.Nome} mostra a linha depois de {alvo.Nome}", tirar is not null);
        var menu = janela.MenuDoGrupo(grupos[0]).Items.OfType<System.Windows.Controls.MenuItem>().ToList();
        Conferir($"{id}: menu do primeiro grupo com Mover para cima apagado e Mover para baixo ativo", menu is [{ IsEnabled: false }, { IsEnabled: true }]);
        await esperar(200);
        salvar($"grupos-arraste-{id}");
        tirar?.Invoke();
    }

    void Conferir(string nome, bool ok) => _verificacoes.Add($"{(ok ? "ok" : "FALHOU")}: {nome}");

    static ResumoDoLote<int> Resumo(string operacao, int oks, int avisos, int erros) => new(operacao,
        [
            .. Enumerable.Range(0, oks).Select(i => Item($"ok{i}", ResultadoDoProjeto<int>.Ok(1))),
            .. Enumerable.Range(0, avisos).Select(i => Item($"av{i}", ResultadoDoProjeto<int>.Aviso("Sem remoto configurado", 1))),
            .. Enumerable.Range(0, erros).Select(i => Item($"er{i}", ResultadoDoProjeto<int>.Falha("rejeitado"))),
        ], false);

    static ItemDoLote<int> Item(string nome, ResultadoDoProjeto<int> resultado) => new(new Projeto(nome, @"C:\exemplo\" + nome), resultado);
}
