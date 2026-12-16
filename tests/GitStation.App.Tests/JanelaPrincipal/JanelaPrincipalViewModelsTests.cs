using System.Collections.Specialized;
using System.IO;
using GitStation.App.Controles;
using GitStation.App.Galeria;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Comandos;
using GitStation.Core.Estado;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;
using GitStation.TestKit;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class JanelaPrincipalViewModelsTests : IDisposable
{
    sealed class RelogioManual : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    sealed class LeitorContador(ILeitorDeSituacao interno) : ILeitorDeSituacao
    {
        public int Leituras { get; private set; }
        public List<string[]> Lotes { get; } = [];

        public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
        {
            Leituras++;
            Lotes.Add([.. projetos.Select(p => p.Caminho)]);
            return interno.LerTodosAsync(projetos, cancelar);
        }
    }

    sealed class OperacaoParada(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso)
        : OperacaoEmLote<int, int>(projetos, dialogos, progresso)
    {
        public TaskCompletionSource Iniciou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override string Id => "t.parada";

        public override string Nome => "Parada";

        protected override async Task<ResultadoDoProjeto<int>> ExecutarEmProjeto(Projeto projeto, int opcoes, CancellationToken cancelar)
        {
            Iniciou.TrySetResult();
            await Liberar.Task;
            return ResultadoDoProjeto<int>.Ok(1);
        }
    }

    readonly string _pasta = Path.Combine(Path.GetTempPath(), "mg" + Guid.NewGuid().ToString("N")[..6]);
    readonly ConfiguracaoDeExemplo _configuracao = new();
    readonly ProjetosConfigurados _projetos;
    readonly SaidaDeOperacoes _saida = new();
    readonly CoordenadorDeOperacoes _coordenador;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly RelogioManual _relogio = new();
    readonly LeitorContador _leitor = new(new LeitorDeExemplo());

    public JanelaPrincipalViewModelsTests()
    {
        _projetos = new ProjetosConfigurados(_configuracao);
        _coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), _saida);
        _preferencias = new PreferenciasDaJanelaServico(new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(_pasta), "janela-principal"));
    }

    public void Dispose()
    {
        _coordenador.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    GradeDeProjetosViewModel Grade() => new(_projetos, _configuracao, _leitor, _coordenador, _relogio);

    /// <summary>Leitura que só termina quando cancelada, como um git demorado.</summary>
    sealed class LeitorQueEspera : ILeitorDeSituacao
    {
        public TaskCompletionSource<CancellationToken> Iniciou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
        {
            Iniciou.TrySetResult(cancelar);
            await Task.Delay(Timeout.Infinite, cancelar);
            return [];
        }
    }

    [Fact]
    public void Indicador_prioriza_projetos_com_conflito_e_preserva_as_demais_pendencias_na_dica()
    {
        EstadoDoProjeto[] estados =
        [
            new(new Projeto("loja", "a")) { Conflitos = 5, Operacao = "rebase em andamento" },
            new(new Projeto("web", "b")) { Conflitos = 1 },
            new(new Projeto("api", "c")) { Operacao = "merge em andamento" },
            new(new Projeto("mobile", "d")) { Falha = "Pasta não encontrada" },
        ];
        var vermelho = IndicadorDeProcessos.Criar(estados, "Pull 1/3", false, false);
        vermelho.Estado.Should().Be(EstadoDosProcessos.Conflito);
        vermelho.Quantidade.Should().Be(2);
        vermelho.Dica.Should().Contain("loja · rebase em andamento").And.Contain("web")
            .And.Contain("api · merge em andamento").And.Contain("Pull 1/3").And.Contain("mobile");
        vermelho.Dica.Split("loja").Should().HaveCount(2);
        var laranja = IndicadorDeProcessos.Criar(estados[2..], "", true, false);
        laranja.Estado.Should().Be(EstadoDosProcessos.Pendente);
        laranja.Quantidade.Should().Be(2);
        laranja.Dica.Should().Contain(GitStation.App.Localizacao.Textos.Ler("FetchAutomaticoConsultando"));
        IndicadorDeProcessos.Criar([], "", false, true).Estado.Should().Be(EstadoDosProcessos.Executando);
        IndicadorDeProcessos.Criar([], "Pull", false, false).Estado.Should().Be(EstadoDosProcessos.Executando);
        IndicadorDeProcessos.Criar([], "", false, false).Estado.Should().Be(EstadoDosProcessos.Livre);
    }

    [Fact]
    public void Filtrar_mexe_so_nas_linhas_que_mudam_e_avisa_a_altura_uma_vez_por_filtragem()
    {
        using var grade = Grade();
        var todos = grade.Visiveis.ToList();
        var lojas = todos.Count(i => i.Corresponde("loja"));
        (lojas, todos.Count - lojas).Should().Match<(int, int)>(c => c.Item1 > 0 && c.Item2 > 0, "os dados de exemplo têm projetos dos dois tipos");
        var avisos = new List<NotifyCollectionChangedAction>();
        var alturas = 0;
        grade.Visiveis.CollectionChanged += (_, e) => avisos.Add(e.Action);
        grade.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(GradeDeProjetosViewModel.LinhasEquivalentes)) alturas++; };

        grade.Busca = "loja";
        avisos.Should().HaveCount(todos.Count - lojas).And.OnlyContain(a => a == NotifyCollectionChangedAction.Remove, "quem bate continua com a linha já criada");
        alturas.Should().Be(1, "a altura da grade e da Saída é recalculada uma vez por filtragem, não por linha");

        avisos.Clear();
        grade.Busca = "";
        avisos.Should().HaveCount(todos.Count - lojas).And.OnlyContain(a => a == NotifyCollectionChangedAction.Add);
        grade.Visiveis.Should().Equal(todos, "cada linha volta ao seu lugar");
        alturas.Should().Be(2);

        grade.Busca = "nada-assim";
        grade.SemLinhas.Should().BeTrue();
        grade.TituloVazio.Should().Contain("nada-assim", "a busca sem resultados continua avisando");
        grade.AlgumCorresponde("nada-assim").Should().BeFalse();
        grade.AlgumCorresponde("loja").Should().BeTrue("a lista de comandos sabe se algum projeto bate antes da grade filtrar");
    }

    [Fact]
    public async Task Descartar_a_grade_cancela_a_leitura_em_andamento_sem_erro_e_sem_reler()
    {
        var leitor = new LeitorQueEspera();
        var grade = new GradeDeProjetosViewModel(_projetos, _configuracao, leitor, _coordenador, _relogio);
        var leitura = grade.LerAsync();
        var token = await leitor.Iniciou.Task;
        token.CanBeCanceled.Should().BeTrue("o git da leitura prende a pasta do projeto: fechar o app precisa interrompê-lo");

        grade.Dispose();

        token.IsCancellationRequested.Should().BeTrue();
        await leitura.WaitAsync(TimeSpan.FromSeconds(5)); // sem OperationCanceledException
        grade.Lendo.Should().BeFalse();
        await grade.AtualizarAsync(); // descartada, não lê de novo
    }

    [Fact]
    public async Task Atualizacao_apos_operacao_le_alvos_antes_dos_demais_e_atualizacao_manual_le_todos_juntos()
    {
        using var grade = Grade();
        var todos = _projetos.Todos;
        await grade.LerAsync([todos[^1]]);
        await grade.AtualizarAsync();

        _leitor.Lotes.Should().HaveCount(3);
        _leitor.Lotes[0].Should().Equal(todos[^1].Caminho);
        _leitor.Lotes[1].Should().Equal(todos.SkipLast(1).Select(p => p.Caminho));
        _leitor.Lotes[2].Should().Equal(todos.Select(p => p.Caminho));
        grade.Visiveis.Should().OnlyContain(item => item.Situacao != null);
    }

    [Fact]
    public void Move_projeto_com_busca_ativa_e_recupera_a_ordem_ao_reabrir()
    {
        var arquivo = new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(_pasta), PreferenciasDaJanela.Nome);
        using var grade = new GradeDeProjetosViewModel(_projetos, _configuracao, _leitor, _coordenador, _relogio, _preferencias);
        var original = grade.Visiveis.Select(i => i.Caminho).ToArray();
        var movido = grade.Visiveis.Last();
        grade.Busca = movido.Nome;
        grade.MoverProjeto(movido, MovimentoDeProjeto.Inicio);
        grade.Busca = "";

        var esperado = original.TakeLast(1).Concat(original.SkipLast(1));
        grade.Visiveis.Select(i => i.Caminho).Should().Equal(esperado);
        _projetos.Todos.Select(p => p.Caminho).Should().Equal(original);
        using var reaberta = new GradeDeProjetosViewModel(_projetos, _configuracao, _leitor, _coordenador, _relogio, new PreferenciasDaJanelaServico(arquivo));
        reaberta.Visiveis.Select(i => i.Caminho).Should().Equal(esperado);

        reaberta.RestaurarOrdem();
        reaberta.Visiveis.Select(i => i.Caminho).Should().Equal(original);
        arquivo.Carregar().Valor.OrdemDosProjetos.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Arraste_posiciona_em_relacao_ao_alvo_mesmo_com_busca_ativa(bool depois)
    {
        using var grade = new GradeDeProjetosViewModel(_projetos, _configuracao, _leitor, _coordenador, _relogio, _preferencias);
        var original = grade.Visiveis.ToList();
        var origem = original.Single(i => i.Nome == "loja-app");
        var referencia = original.Single(i => i.Nome == "loja-web");
        grade.Busca = "loja";
        origem.Marcado = true;

        grade.MoverProjeto(origem, referencia, depois).Should().BeTrue();
        grade.MoverProjeto(origem, referencia, depois).Should().BeFalse();
        grade.Busca = "";

        original.Remove(origem);
        original.Insert(original.IndexOf(referencia) + (depois ? 1 : 0), origem);
        grade.Visiveis.Should().Equal(original);
        origem.Marcado.Should().BeTrue();
        _preferencias.Valor.OrdemDosProjetos.Should().Equal(original.Select(i => i.Caminho));
    }

    BarraLateralViewModel Barra() => new(_projetos, _configuracao, _preferencias,
            new GitStation.Core.Personalizacao.ServicoDePreferencias(new Armazenamento<GitStation.Core.Personalizacao.PreferenciasDeAparencia>(new PastaDeDados(_pasta), "aparencia", padrao: () => new GitStation.Core.Personalizacao.PreferenciasDeAparencia())));

    [Fact]
    public void Grupos_personalizados_tem_cores_distintas_na_barra_lateral()
    {
        var tons = BarraLateralViewModel.TonsDosGrupos(
            [new("a", "Framework-Web"), new("b", "Vendas Web"), new("c", "Vendas Web/App"),
             new("fw", "Framework") { Familia = Familias.Framework }]);

        new[] { tons["a"], tons["b"], tons["c"], tons[GruposEspeciais.Todos] }.Should().OnlyHaveUniqueItems();
        tons[GruposEspeciais.SemGrupo].Should().Be(TomDeCor.Neutro);
        tons["fw"].Should().Be(TomDeCor.GrupoFw);
    }

    [Fact]
    public void Clique_no_grupo_deixa_so_ele_marcado_e_clicar_de_novo_limpa()
    {
        var barra = Barra();
        var web = barra.Grupos.First(g => g.Id == "WEB");
        var fw = barra.Grupos.First(g => g.Id == "FRAMEWORK");

        barra.AlternarGrupo(web, somar: false);
        web.Texto.Should().Be("3/3");
        barra.AlternarGrupo(fw, somar: false);
        web.Marcados.Should().Be(0, "o clique simples troca a selecao");
        fw.Completo.Should().BeTrue();

        barra.AlternarGrupo(fw, somar: false);
        _projetos.Marcados.Should().BeEmpty();
    }

    [Fact]
    public void Shift_soma_grupos_e_tira_o_grupo_quando_ja_esta_inteiro()
    {
        var barra = Barra();
        var web = barra.Grupos.First(g => g.Id == "WEB");
        var fw = barra.Grupos.First(g => g.Id == "FRAMEWORK");

        barra.AlternarGrupo(web, somar: true);
        barra.AlternarGrupo(fw, somar: true);
        _projetos.Marcados.Should().HaveCount(6);
        barra.Grupos.First(g => g.EhTodos).Texto.Should().Be("6/9");
        barra.Grupos.First(g => g.EhTodos).Fracao.Should().BeApproximately(6.0 / 9, 0.001);

        barra.AlternarGrupo(web, somar: true);
        _projetos.Marcados.Select(p => p.Nome).Should().OnlyContain(n => n.StartsWith("framework", StringComparison.Ordinal));
    }

    [Fact]
    public void Grupo_Todos_marca_tudo_e_Limpar_selecao_desmarca()
    {
        var barra = Barra();
        barra.AlternarGrupo(barra.Grupos.First(g => g.EhTodos), somar: false);
        _projetos.Marcados.Should().HaveCount(9);
        barra.LimparSelecaoCommand.Execute(null);
        _projetos.Marcados.Should().BeEmpty();
    }

    [Fact]
    public void Marcar_pela_linha_sincroniza_projetos_e_cabecalho()
    {
        var grade = Grade();
        grade.TodosMarcados.Should().BeFalse();

        grade.Visiveis[0].Marcado = true;
        _projetos.Marcados.Should().ContainSingle();
        grade.TodosMarcados.Should().BeNull("so alguns marcados");

        grade.AlternarTodosCommand.Execute(null);
        grade.TodosMarcados.Should().BeTrue();
        _projetos.Marcados.Should().HaveCount(9);
    }

    [Fact]
    public void Marcar_pelo_grupo_atualiza_as_linhas()
    {
        var grade = Grade();
        _projetos.MarcarGrupo("APP", true);
        grade.Visiveis.Where(i => i.Marcado).Select(i => i.Nome).Should().Equal("loja-app");
    }

    [Fact]
    public async Task Busca_ativa_reflete_a_versao_apos_leitura()
    {
        using var grade = Grade();
        grade.Busca = "9.4.1";
        await grade.LerAsync();
        grade.Visiveis.Should().NotBeEmpty().And.OnlyContain(i => i.Versao == "9.4.1");
    }

    [Fact]
    public void Busca_filtra_e_estado_vazio_cita_o_texto()
    {
        var grade = Grade();
        grade.Busca = "FRAMEWORK";
        grade.Visiveis.Should().HaveCount(4);
        grade.SemLinhas.Should().BeFalse();

        grade.Busca = "nada-assim";
        grade.SemLinhas.Should().BeTrue();
        grade.TituloVazio.Should().Be("Nenhum projeto combina com \"nada-assim\"");

        grade.LimparBusca();
        grade.Visiveis.Should().HaveCount(9);
    }

    [Fact]
    public void Marcar_visiveis_marca_so_os_filtrados_e_a_marcacao_sobrevive_a_busca()
    {
        var grade = Grade();
        grade.Busca = "loja";
        grade.MarcarVisiveis(true);
        _projetos.Marcados.Should().HaveCount(4);
        grade.Busca = "";
        grade.QuantidadeMarcada.Should().Be(4);
    }

    [Fact]
    public void Cabecalho_avisa_quantos_marcados_a_busca_esconde()
    {
        var grade = Grade();
        _projetos.MarcarGrupo("APP", true);
        grade.TemMarcadosForaDaBusca.Should().BeFalse();

        grade.Busca = "FRAMEWORK";
        grade.TemMarcadosForaDaBusca.Should().BeTrue();
        grade.TextoForaDaBusca.Should().Be("Fora da busca: 1. Continuam no lote.");
        grade.DicaDoLote.Should().Be("loja-app (fora da busca)");

        grade.LimparBusca();
        grade.TemMarcadosForaDaBusca.Should().BeFalse();
    }

    [Fact]
    public async Task Situacao_lida_preenche_icones_etiquetas_e_branch()
    {
        var grade = Grade();
        await grade.LerAsync();

        var web = grade.Visiveis.First(i => i.Nome == "loja-web");
        web.TemAlteracoes.Should().BeTrue();
        web.Limpo.Should().BeFalse();
        web.TipoDaBranch.Should().Be(TipoDeBranch.Atividade);
        web.ArquivosTexto.Should().Be("4");
        web.Versao.Should().Be("9.4.1");
        web.EtiquetasDeOrigin.Select(e => e.Texto).Should().Equal("↑2", "↓1");
        grade.Visiveis.First(i => i.Nome == "loja-core").Limpo.Should().BeTrue();
        var core = grade.Visiveis.First(i => i.Nome == "framework-core");
        core.TipoDaBranch.Should().Be(TipoDeBranch.Detached);
        core.Alterado.Should().BeTrue("arquivo não versionado já é uma pendência");
        core.Limpo.Should().BeFalse();
        grade.Visiveis.First(i => i.Nome == "framework-util").RequerAtencao.Should().BeTrue("rebase em andamento");
        grade.Visiveis.First(i => i.Nome == "framework-tc").RequerAtencao.Should().BeTrue("falha de leitura");
    }

    [Fact]
    public async Task Grade_so_mostra_o_que_pede_atencao_e_separa_limpo_de_ainda_lendo()
    {
        var grade = Grade();
        grade.Visiveis.Should().OnlyContain(i => i.AguardandoSituacao && !i.Limpo, "antes da leitura a célula diz \"lendo…\", não \"limpo\"");
        await grade.LerAsync();

        var limpo = grade.Visiveis.First(i => i.Nome == "loja-core");
        (limpo.AguardandoSituacao, limpo.Limpo).Should().Be((false, true));
        limpo.EtiquetasResumidas.Should().BeEmpty("limpo é o normal: a célula fica vazia");
        limpo.DicaDaSituacao.Should().Contain("limpo", "a dica ainda diz que foi lido e está limpo");
        grade.Visiveis.SelectMany(i => i.EtiquetasResumidas.Concat(i.EtiquetasDeOrigin)).Select(e => e.Texto)
            .Should().NotContain(["limpo", "em dia"]);
        grade.Visiveis.First(i => i.Nome == "loja-web").EtiquetasResumidas.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Leitura_ao_voltar_o_foco_respeita_o_intervalo_de_5_segundos()
    {
        var grade = Grade();
        await grade.LerAsync();
        _leitor.Leituras.Should().Be(1);

        _relogio.Agora += TimeSpan.FromSeconds(4);
        await grade.AtualizarAoFocarAsync();
        _leitor.Leituras.Should().Be(1, "menos de 5 s desde a ultima leitura");

        _relogio.Agora += TimeSpan.FromSeconds(2);
        await grade.AtualizarAoFocarAsync();
        _leitor.Leituras.Should().Be(2);

        await grade.AtualizarAsync();
        _leitor.Leituras.Should().Be(3, "F5 ignora o intervalo");
    }

    [Fact]
    public async Task Nao_le_durante_operacao()
    {
        var grade = Grade();
        var operacao = new OperacaoParada(_projetos, new DialogosFalsos(), _coordenador);
        _projetos.MarcarGrupo(GruposEspeciais.Todos, true);
        var execucao = _coordenador.ExecutarAsync(operacao, 0);
        await operacao.Iniciou.Task;

        await grade.LerAsync();
        _leitor.Leituras.Should().Be(0);

        operacao.Liberar.SetResult();
        await execucao;
    }

    [Fact]
    public void Motivos_bloqueiam_pilulas_com_dica()
    {
        var catalogo = new CatalogoDeComandos();

        catalogo.Adicionar(new Comando("git.pull", "Pull", _ => Task.CompletedTask, Habilitado: () => _projetos.Marcados.Count > 0));
        catalogo.Adicionar(new Comando("git.cherry-pick", "Cherry-pick", _ => Task.CompletedTask, Habilitado: () => false));
        var barra = new BarraDeAcoesViewModel(catalogo, _coordenador, _projetos);

        barra.Acoes[0].Motivo.Should().Be("Em breve", "comando ausente do catalogo");
        barra.Acoes[1].Motivo.Should().Be("Marque ao menos um projeto na grade");
        barra.Acoes[6].Motivo.Should().Be("Marque ao menos um projeto na grade", "cherry-pick agora é real; só falta selecionar");
        barra.Acoes[3].Motivo.Should().Be("Em breve", "comando ausente do catalogo");

        _projetos.MarcarGrupo("WEB", true);
        barra.Acoes[1].Habilitada.Should().BeTrue("a selecao reavalia as pilulas");
    }

    [Fact]
    public void Saida_detalhada_salva_preferencia_e_ativa_captura()
    {
        using var saida = new SaidaViewModel(_saida, _preferencias);
        saida.Detalhada.Should().BeFalse();
        saida.Detalhada = true;

        _saida.DetalharGit.Should().BeTrue();
        _preferencias.Valor.SaidaDetalhada.Should().BeTrue();
        using var reaberta = new SaidaViewModel(_saida, _preferencias);
        reaberta.Detalhada.Should().BeTrue();

        reaberta.Detalhada = false;
        _saida.DetalharGit.Should().BeFalse();
    }

    [Fact]
    public void Saida_abre_sozinha_em_erro_e_Limpar_esvazia()
    {
        var saida = new SaidaViewModel(_saida, _preferencias);
        saida.Alternar();
        saida.Recolhida.Should().BeTrue();

        _saida.Escrever("tudo certo", TipoDeLinha.Ok);
        saida.Recolhida.Should().BeTrue();
        saida.UltimaLinha!.Texto.Should().Be("tudo certo");

        _saida.Escrever("falhou", TipoDeLinha.Erro);
        saida.Recolhida.Should().BeFalse();
        _preferencias.Valor.SaidaRecolhida.Should().BeFalse();

        _saida.Limpar();
        saida.Linhas.Should().BeEmpty();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(30)]
    public void Altura_a_grade_ocupa_so_as_linhas_e_a_Saida_fica_com_o_resto(int linhas)
    {
        var a = CalculoDeAlturas.Calcular(700, linhas, 190, recolhida: false);
        (a.Grade + a.Saida + CalculoDeAlturas.Divisoria).Should().BeApproximately(700, 0.01);
        if (linhas == 4) a.Saida.Should().BeGreaterThan(190, "poucas linhas: sobra espaco para a Saida");
        else a.Saida.Should().Be(190, "muitas linhas: a Saida fica no que o usuario arrastou e a grade rola");
    }

    [Fact]
    public void Altura_usa_as_medidas_reais_da_grade_para_nao_cortar_a_ultima_linha()
    {
        // 3 projetos, cabeçalho medido de 42 px e linhas de 33 px: a grade precisa de 42 + 3 × 33 + 2.
        var a = CalculoDeAlturas.Calcular(700, 3, 190, recolhida: false, cabecalho: 42, linha: 33);

        a.Grade.Should().Be(42 + (3 * 33) + 2);
    }

    [Fact]
    public void Altura_recolhida_deixa_a_grade_com_quase_tudo_e_arrastar_respeita_os_limites()
    {
        var recolhida = CalculoDeAlturas.Calcular(700, 4, 190, recolhida: true);
        recolhida.Saida.Should().Be(CalculoDeAlturas.SaidaRecolhida);
        recolhida.Grade.Should().BeGreaterThan(600);

        CalculoDeAlturas.AposArrastar(190, 1000, 700).Should().Be(CalculoDeAlturas.SaidaMinima);
        CalculoDeAlturas.AposArrastar(190, -1000, 700).Should().Be(700 - CalculoDeAlturas.Divisoria - CalculoDeAlturas.GradeMinima);
        CalculoDeAlturas.AposArrastar(190, -20, 700).Should().Be(210, "arrastar para cima aumenta a Saida");
    }

    [Fact]
    public void Estado_da_barra_lateral_e_salvo()
    {
        var barra = Barra();
        barra.Alternar();
        barra.Recolhida.Should().BeTrue();
        new PreferenciasDaJanelaServico(new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(_pasta), "janela-principal"))
            .Valor.BarraRecolhida.Should().BeTrue();
    }
}
