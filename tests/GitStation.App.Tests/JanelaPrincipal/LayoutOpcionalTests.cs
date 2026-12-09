using System.IO;
using GitStation.App.Controles;
using GitStation.App.Galeria;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>As quatro opções de layout da tela de projetos (Configurações &gt; Aparência) e a lateral nova: o que é lógica, sem janela.</summary>
public sealed class LayoutOpcionalTests : IDisposable
{
    sealed class RelogioFixo : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = new(2026, 12, 4, 15, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    sealed class LeitorDeCommitsContador(ILeitorDeUltimoCommit interno) : ILeitorDeUltimoCommit
    {
        public int Leituras { get; private set; }

        public Task<IReadOnlyDictionary<string, UltimoCommit>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
        {
            Leituras++;
            return interno.LerTodosAsync(projetos, cancelar);
        }
    }

    sealed class LeitorComOid : ILeitorDeSituacao, ILeitorDeUltimoCommit
    {
        public string Oid { get; set; } = "abc";

        public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default) =>
            Task.FromResult<IReadOnlyList<SituacaoDoProjeto>>([.. projetos.Select(p => new SituacaoDoProjeto(new(p) { Oid = Oid }, ""))]);

        Task<IReadOnlyDictionary<string, UltimoCommit>> ILeitorDeUltimoCommit.LerTodosAsync(
            IReadOnlyList<Projeto> projetos, CancellationToken cancelar) =>
            Task.FromResult<IReadOnlyDictionary<string, UltimoCommit>>(projetos.ToDictionary(p => p.Caminho,
                _ => new UltimoCommit(Oid, "Autor", DateTimeOffset.UnixEpoch, "Assunto"), StringComparer.OrdinalIgnoreCase));
    }

    readonly string _pasta = Path.Combine(Path.GetTempPath(), "mgl" + Guid.NewGuid().ToString("N")[..6]);
    readonly ConfiguracaoDeExemplo _configuracao = new();
    readonly ProjetosConfigurados _projetos;
    readonly SaidaDeOperacoes _saida = new();
    readonly CoordenadorDeOperacoes _coordenador;
    readonly PreferenciasDaJanelaServico _janela;
    readonly ServicoDePreferencias _aparencia;
    readonly RelogioFixo _relogio = new();

    public LayoutOpcionalTests()
    {
        _projetos = new ProjetosConfigurados(_configuracao);
        _coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), _saida);
        _janela = new PreferenciasDaJanelaServico(new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(_pasta), PreferenciasDaJanela.Nome));
        _aparencia = NovasPreferencias();
    }

    public void Dispose()
    {
        _coordenador.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    ServicoDePreferencias NovasPreferencias() => new(new Armazenamento<PreferenciasDeAparencia>(
        new PastaDeDados(_pasta), PreferenciasDeAparencia.Nome, padrao: () => new PreferenciasDeAparencia()));

    GradeDeProjetosViewModel Grade(ILeitorDeUltimoCommit? commits = null) => new(
        _projetos, _configuracao, new LeitorDeExemplo(), _coordenador, _relogio, _janela, _aparencia, commits ?? new LeitorDeUltimoCommitDeExemplo(_relogio));

    static ResumoDoLote<int> Resumo(string operacao, int oks, int avisos, int erros) => new(operacao,
        [
            .. Enumerable.Range(0, oks).Select(i => Item($"ok{i}", ResultadoDoProjeto<int>.Ok(1))),
            .. Enumerable.Range(0, avisos).Select(i => Item($"av{i}", ResultadoDoProjeto<int>.Aviso("aviso", 1))),
            .. Enumerable.Range(0, erros).Select(i => Item($"er{i}", ResultadoDoProjeto<int>.Falha("falhou"))),
        ], false);

    static ItemDoLote<int> Item(string nome, ResultadoDoProjeto<int> resultado) => new(new Projeto(nome, @"C:\" + nome), resultado);

    // ---- preferências ----

    [Fact]
    public void As_quatro_opcoes_nascem_desligadas_e_ficam_gravadas()
    {
        var padrao = new PreferenciasDeAparencia();
        (padrao.BarraDeAcoesFlutuante, padrao.AgruparProjetosPorGrupo, padrao.LinhasDetalhadas, padrao.SaidaEmFaixa).Should().Be((false, false, false, false));

        _aparencia.Alterar(p => p with { BarraDeAcoesFlutuante = true, AgruparProjetosPorGrupo = true, LinhasDetalhadas = true, SaidaEmFaixa = true });

        var relidas = NovasPreferencias().Valor;
        (relidas.BarraDeAcoesFlutuante, relidas.AgruparProjetosPorGrupo, relidas.LinhasDetalhadas, relidas.SaidaEmFaixa).Should().Be((true, true, true, true));
    }

    [Fact]
    public void Aparencia_antiga_sem_as_opcoes_abre_com_a_tela_de_sempre()
    {
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(Path.Combine(_pasta, PreferenciasDeAparencia.Nome + ".json"), """{ "versao": 1, "dados": { "densidade": "Compacta", "lateralClara": true } }""");

        var lidas = NovasPreferencias().Valor;

        lidas.LateralClara.Should().BeTrue();
        (lidas.BarraDeAcoesFlutuante, lidas.AgruparProjetosPorGrupo, lidas.LinhasDetalhadas, lidas.SaidaEmFaixa).Should().Be((false, false, false, false));
    }

    // ---- agrupar por grupo ----

    [Fact]
    public async Task Agrupada_cada_linha_tem_o_grupo_principal_na_ordem_da_lateral_com_resumo()
    {
        using var grade = Grade();
        grade.Agrupar.Should().BeFalse();
        _aparencia.Alterar(p => p with { AgruparProjetosPorGrupo = true });
        await grade.LerAsync();

        grade.Agrupar.Should().BeTrue();
        var ordemDoCatalogo = _configuracao.Catalogo.Grupos.Select(g => g.Id).Append(GruposEspeciais.SemGrupo).ToList();
        grade.Grupos.OrderBy(g => g.Ordem).Select(g => g.Id).Should().Equal(ordemDoCatalogo);
        foreach (var item in grade.Visiveis) item.Grupo!.Id.Should().Be(item.Projeto.GrupoPrincipal);

        var web = grade.Visiveis.First(i => i.Nome == "loja-web").Grupo!;
        web.Resumo.Should().Be("3 projetos · 1 com alterações");
        grade.Visiveis.First(i => i.Nome == "projeto-avulso").Grupo!.Resumo.Should().Be("1 projeto");
    }

    [Fact]
    public void Linhas_da_grade_agrupada_contam_cabecalhos_e_tiram_os_grupos_recolhidos()
    {
        using var grade = Grade();
        grade.LinhasEquivalentes.Should().Be(grade.Visiveis.Count);
        _aparencia.Alterar(p => p with { AgruparProjetosPorGrupo = true });
        var grupos = grade.Visiveis.Select(i => i.Grupo).Distinct().ToList();

        grade.LinhasEquivalentes.Should().Be(grade.Visiveis.Count + grupos.Count);
        var web = grupos.Single(g => g!.Id == Familias.Web)!;
        web.Expandido = false;
        grade.LinhasEquivalentes.Should().Be(grade.Visiveis.Count + grupos.Count - 3);
    }

    [Fact]
    public void Agrupada_subir_e_descer_trocam_so_com_o_vizinho_do_mesmo_grupo()
    {
        using var grade = Grade();
        _aparencia.Alterar(p => p with { AgruparProjetosPorGrupo = true });
        var ultimoDaWeb = grade.Visiveis.Last(i => i.Grupo!.Id == Familias.Web);

        grade.MoverProjeto(ultimoDaWeb, MovimentoDeProjeto.Baixo);
        grade.Visiveis.Last(i => i.Grupo!.Id == Familias.Web).Should().BeSameAs(ultimoDaWeb);

        grade.MoverProjeto(ultimoDaWeb, MovimentoDeProjeto.Inicio);
        grade.Visiveis.First(i => i.Grupo!.Id == Familias.Web).Should().BeSameAs(ultimoDaWeb);
    }

    // ---- outros grupos na linha ----

    /// <summary>Os dados de exemplo com o loja-app (principal APP) também nos grupos WEB e FRAMEWORK, e o loja-web também no APP.</summary>
    sealed class ConfiguracaoComVariosGrupos : IConfiguracaoDeProjetos
    {
        readonly ConfiguracaoDeExemplo _exemplo = new();

        public ConfiguracaoComVariosGrupos() => Projetos = [.. _exemplo.Projetos.Select(p => p.Nome switch
        {
            "loja-app" => p with { Grupos = [Familias.Framework, .. p.Grupos, Familias.Web] },
            "loja-web" => p with { Grupos = [.. p.Grupos, Familias.App] },
            _ => p,
        })];

        public event EventHandler? Alterado { add { } remove { } }

        public bool Ligado => false;

        public CatalogoDeProjetos Catalogo => _exemplo.Catalogo;

        public IReadOnlyList<Projeto> Projetos { get; }

        public string Aviso => "";

        public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo) => _exemplo.Salvar(catalogo);

        public Resultado<Nada> SalvarModoBeta(bool ligado) => _exemplo.SalvarModoBeta(ligado);

        public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados) =>
            _exemplo.SalvarRaiz(raiz, encontrados, mostrados);
    }

    [Fact]
    public void Outros_grupos_na_linha_aparecem_so_com_a_opcao_e_sem_o_principal()
    {
        var configuracao = new ConfiguracaoComVariosGrupos();
        using var grade = new GradeDeProjetosViewModel(new ProjetosConfigurados(configuracao), configuracao, new LeitorDeExemplo(), _coordenador,
            _relogio, _janela, _aparencia, new LeitorDeUltimoCommitDeExemplo(_relogio));
        var app = grade.Visiveis.Single(i => i.Nome == "loja-app");
        var web = grade.Visiveis.Single(i => i.Nome == "loja-web");
        app.TemOutrosGrupos.Should().BeFalse();

        _aparencia.Alterar(p => p with { OutrosGruposNaLinha = true });

        var nomes = configuracao.Catalogo;
        app.OutrosGrupos!.Texto.Should().Be("também em 2 grupos");
        app.DicaDosOutrosGrupos.Should().Be($"Também em: {nomes.NomeDoGrupo(Familias.Web)}, {nomes.NomeDoGrupo(Familias.Framework)}", "na ordem da lateral");
        app.OutrosGrupos.Tom.Should().Be(BarraLateralViewModel.TonsDosGrupos(nomes.Grupos)[Familias.Web]);
        web.OutrosGrupos!.Texto.Should().Be($"também em {nomes.NomeDoGrupo(Familias.App)}");
        grade.Visiveis.Where(i => i.Nome is not ("loja-app" or "loja-web")).Should().OnlyContain(i => !i.TemOutrosGrupos);

        _aparencia.Alterar(p => p with { OutrosGruposNaLinha = false });
        app.TemOutrosGrupos.Should().BeFalse();
        app.DicaDosOutrosGrupos.Should().BeNull();
    }

    // ---- linhas detalhadas ----

    [Fact]
    public async Task Ultimo_commit_so_e_lido_com_linhas_detalhadas_e_mostra_tempo_e_autor()
    {
        var contador = new LeitorDeCommitsContador(new LeitorDeUltimoCommitDeExemplo(_relogio));
        using var grade = Grade(contador);
        await grade.LerAsync();
        contador.Leituras.Should().Be(0);
        grade.Visiveis.Should().OnlyContain(i => i.UltimoCommit == null);

        _aparencia.Alterar(p => p with { LinhasDetalhadas = true });
        await Task.Yield();
        await grade.LerAsync();

        contador.Leituras.Should().BeGreaterThan(0);
        var primeiro = grade.Visiveis.Single(i => i.Caminho == _projetos.Todos[0].Caminho);
        primeiro.UltimoCommitAssunto.Should().Be("Ajusta o cálculo do frete por região");
        primeiro.UltimoCommitDetalhe.Should().Be("há 14 min · Ana Souza");
        primeiro.UltimoCommitDica.Should().Contain("Ana Souza");
    }

    [Fact]
    public async Task Grade_reusa_ultimo_commit_ate_mudar_o_oid()
    {
        _aparencia.Alterar(p => p with { LinhasDetalhadas = true });
        var leitor = new LeitorComOid();
        var contador = new LeitorDeCommitsContador(leitor);
        using var grade = new GradeDeProjetosViewModel(_projetos, _configuracao, leitor, _coordenador, _relogio, _janela, _aparencia, contador);

        await grade.LerAsync();
        contador.Leituras.Should().Be(1);
        await grade.LerAsync();
        contador.Leituras.Should().Be(1);
        leitor.Oid = "def";
        await grade.LerAsync();
        contador.Leituras.Should().Be(2);
        grade.Visiveis.Should().OnlyContain(i => i.UltimoCommit!.Hash == "def");
    }

    // ---- Saída em faixa ----

    SaidaViewModel Saida(AtividadeDaSessao atividade) => new(_saida, _janela, atividade, _aparencia, _relogio);

    [Fact]
    public void Em_faixa_a_Saida_comeca_recolhida_com_38_px_sem_gravar_o_recolhido()
    {
        _aparencia.Alterar(p => p with { SaidaEmFaixa = true });
        using var saida = Saida(new AtividadeDaSessao());
        saida.AlturaDisponivel = 600;

        saida.Recolhida.Should().BeTrue();
        saida.AlturaDaSaida.Should().Be(CalculoDeAlturas.SaidaEmFaixa);
        _janela.Valor.SaidaRecolhida.Should().BeFalse();

        _aparencia.Alterar(p => p with { SaidaEmFaixa = false });
        saida.Recolhida.Should().BeFalse();
        saida.EmFaixa.Should().BeFalse();
    }

    [Fact]
    public void Faixa_mostra_a_ultima_operacao_com_etiquetas_e_tempo()
    {
        var atividade = new AtividadeDaSessao(relogio: _relogio);
        using var saida = Saida(atividade);
        saida.FaixaTitulo.Should().Be("Nenhuma operação nesta sessão");

        atividade.Registrar(Resumo("Fetch", oks: 2, avisos: 1, erros: 1));
        _relogio.Agora += TimeSpan.FromMinutes(3);
        saida.AtualizarFaixa();

        saida.FaixaTitulo.Should().Be("Fetch");
        saida.FaixaQuando.Should().Be("há 3 min");
        saida.FaixaEtiquetas.Select(e => (e.Texto, e.Tom)).Should().Equal(("2 ok", TomDeCor.Verde), ("1 aviso", TomDeCor.Amarelo), ("1 erro", TomDeCor.Vermelho));
    }

    [Fact]
    public void Abrir_log_abre_a_Saida_recolhida()
    {
        _aparencia.Alterar(p => p with { SaidaEmFaixa = true });
        using var saida = Saida(new AtividadeDaSessao());
        saida.Abrir();
        saida.Recolhida.Should().BeFalse();
        saida.Abrir();
        saida.Recolhida.Should().BeFalse();
    }

    [Fact]
    public void Alturas_usam_a_faixa_recolhida_e_reservam_a_folga_da_barra_flutuante()
    {
        CalculoDeAlturas.Calcular(500, 3, 100, recolhida: true, alturaRecolhida: CalculoDeAlturas.SaidaEmFaixa).Saida.Should().Be(CalculoDeAlturas.SaidaEmFaixa);
        var sem = CalculoDeAlturas.Calcular(500, 3, 100, recolhida: false, cabecalho: 34, linha: 32);
        var com = CalculoDeAlturas.Calcular(500, 3, 100, recolhida: false, cabecalho: 34, linha: 32, folga: 60);
        com.Grade.Should().Be(sem.Grade + 60);
    }

    // Medidas do teste manual: linhas detalhadas (44 px), cabeçalho 40 px, barra flutuante com margem (58 px).
    const double Cabecalho = 40, Linha = 44, Barra = 58;
    static readonly double _gradeComBarra = Cabecalho + Barra + (CalculoDeAlturas.LinhasAcimaDaBarra * Linha) + 2;

    [Fact]
    public void Saida_no_tamanho_padrao_deixa_a_grade_inteira_acima_da_barra()
    {
        var alturas = CalculoDeAlturas.Calcular(580, 6, 190, recolhida: false, Cabecalho, Linha, folga: Barra);

        alturas.Saida.Should().BeGreaterThanOrEqualTo(190);
        alturas.Grade.Should().Be(Cabecalho + (6 * Linha) + 2 + Barra, "as seis linhas cabem inteiras acima da barra");
    }

    [Fact]
    public void Saida_arrastada_bem_maior_para_onde_a_barra_ainda_deixa_duas_linhas()
    {
        var preferida = CalculoDeAlturas.AposArrastar(190, deslocamento: -400, disponivel: 580, Cabecalho, Linha, Barra);
        var alturas = CalculoDeAlturas.Calcular(580, 6, preferida, recolhida: false, Cabecalho, Linha, folga: Barra);

        alturas.Grade.Should().Be(_gradeComBarra);
        (alturas.Grade + alturas.Saida + CalculoDeAlturas.Divisoria).Should().Be(580);
    }

    [Fact]
    public void Preferencia_grande_salva_antes_tambem_e_limitada_pela_barra()
    {
        var alturas = CalculoDeAlturas.Calcular(580, 6, 450, recolhida: false, Cabecalho, Linha, folga: Barra);

        alturas.Grade.Should().Be(_gradeComBarra);
    }

    [Fact]
    public void Janela_minima_encolhe_a_Saida_antes_de_a_barra_cobrir_a_grade()
    {
        // Abaixo da grade mínima + Saída mínima: com a barra, a grade tem prioridade e a Saída cede até o tamanho recolhido.
        var apertada = CalculoDeAlturas.Calcular(260, 6, 450, recolhida: false, Cabecalho, Linha, folga: Barra);
        apertada.Grade.Should().Be(_gradeComBarra);
        apertada.Saida.Should().BeLessThan(CalculoDeAlturas.SaidaMinima).And.BeGreaterThanOrEqualTo(CalculoDeAlturas.SaidaRecolhida);

        // Sem a barra, a regra de sempre: a Saída aberta não fica abaixo do mínimo.
        CalculoDeAlturas.Calcular(200, 6, 450, recolhida: false, Cabecalho, Linha).Saida.Should().Be(CalculoDeAlturas.SaidaMinima);
    }

    [Fact]
    public void Barra_em_duas_linhas_reserva_mais_espaco_na_grade() =>
        CalculoDeAlturas.MinimaDaGrade(Cabecalho, Linha, folga: 100).Should().Be(Cabecalho + 100 + (2 * Linha) + 2);

    // ---- lateral: saúde, atividade e fetch ----

    [Fact]
    public void Saude_do_grupo_conta_limpos_alterados_e_atencao_e_ignora_os_nao_lidos()
    {
        Projeto[] projetos = [new("a", @"C:\a"), new("b", @"C:\b"), new("c", @"C:\c"), new("d", @"C:\d"), new("e", @"C:\e")];
        var saude = new Dictionary<string, SaudeDoProjeto>(StringComparer.OrdinalIgnoreCase)
        {
            [@"c:\A"] = SaudeDoProjeto.Limpo, [@"C:\b"] = SaudeDoProjeto.Limpo, [@"C:\c"] = SaudeDoProjeto.Alterado, [@"C:\d"] = SaudeDoProjeto.Atencao,
        };

        SaudeDoGrupo.Contar(projetos, saude).Should().Be(new SaudeDoGrupo(2, 1, 1));
        SaudeDoGrupo.Contar(projetos, new Dictionary<string, SaudeDoProjeto>()).Lidos.Should().Be(0);
    }

    [Fact]
    public async Task Lateral_recebe_a_saude_de_cada_grupo_depois_da_leitura()
    {
        using var grade = Grade();
        using var lateral = new BarraLateralViewModel(_projetos, _configuracao, _janela, _aparencia);
        lateral.Grupos.Should().OnlyContain(g => g.Saude.Lidos == 0);
        await grade.LerAsync();

        lateral.AtualizarSaude(grade.Saude());

        var web = lateral.Grupos.Single(g => g.Id == Familias.Web).Saude;
        web.Should().Be(new SaudeDoGrupo(Limpos: 2, Alterados: 1, Atencao: 0));
        lateral.Grupos.Single(g => g.EhTodos).Saude.Lidos.Should().Be(_projetos.Todos.Count);
        lateral.Grupos.Single(g => g.Id == Familias.Web).Dica.Should().Contain("2 limpos · 1 alterados · 0 pedem atenção");
    }

    [Fact]
    public void Segmentos_da_barra_de_saude_seguem_a_proporcao_sem_segmento_vazio()
    {
        SegmentosDeSaude.Calcular(0, 0, 0, 100).Should().BeEmpty();
        SegmentosDeSaude.Calcular(4, 0, 0, 100).Should().Equal((0.0, 100.0, 0));

        var tres = SegmentosDeSaude.Calcular(2, 1, 1, 102);
        tres.Select(s => s.Tipo).Should().Equal(0, 1, 2);
        tres[0].Largura.Should().Be(49);
        tres[1].Inicio.Should().Be(50);
        (tres[^1].Inicio + tres[^1].Largura).Should().BeApproximately(102, 0.001);
        SegmentosDeSaude.Calcular(100, 0, 1, 50).Single(s => s.Tipo == 2).Largura.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void Atividade_da_lateral_mostra_as_ultimas_quatro_com_titulo_e_detalhe()
    {
        var atividade = new AtividadeDaSessao(relogio: _relogio);
        using var lateral = new BarraLateralViewModel(_projetos, _configuracao, _janela, _aparencia, atividade, _relogio);
        lateral.SemAtividade.Should().BeTrue();

        for (var i = 1; i <= 5; i++) atividade.Registrar(Resumo($"Op{i}", oks: i, avisos: 0, erros: 0));
        atividade.Registrar(Resumo("Fetch", oks: 2, avisos: 1, erros: 0));
        _relogio.Agora += TimeSpan.FromMinutes(4);
        lateral.AtualizarAtividade();

        lateral.Atividade.Should().HaveCount(BarraLateralViewModel.AtividadesVisiveis);
        var fetch = lateral.Atividade[0];
        fetch.Titulo.Should().Be("Fetch em 3 projetos");
        fetch.Detalhe.Should().Be("2 ok · 1 aviso · há 4 min");
        fetch.Situacao.Should().Be(SituacaoDaAtividade.Aviso);
        lateral.Atividade[1].Titulo.Should().Be("Op5 em 5 projetos");
        ApresentacaoDaAtividade.Titulo(RegistroDeAtividade.De(Resumo("Push", 1, 0, 0), _relogio.Agora)).Should().Be("Push em 1 projeto");
    }

    [Theory]
    [InlineData(5 * 60, "próximo em 5 min", 0.0)]
    [InlineData(150, "próximo em 3 min", 0.5)]
    [InlineData(61, "próximo em 2 min", 239.0 / 300)]
    [InlineData(40, "próximo em menos de 1 min", 260.0 / 300)]
    [InlineData(-5, "próximo em menos de 1 min", 1.0)]
    public void Contagem_do_fetch_automatico(int segundosParaOProximo, string texto, double fracao)
    {
        var agora = _relogio.Agora;
        var contagem = ContagemDoFetch.Calcular(true, false, agora.AddSeconds(segundosParaOProximo), agora, TimeSpan.FromMinutes(5));

        contagem.Texto.Should().Be(texto);
        contagem.Fracao.Should().BeApproximately(fracao, 0.0001);
    }

    [Fact]
    public void Contagem_do_fetch_desligado_ou_buscando()
    {
        var agora = _relogio.Agora;
        ContagemDoFetch.Calcular(false, false, null, agora, TimeSpan.FromMinutes(5)).Should().Be(new ContagemDoFetch("desligado", 0));
        ContagemDoFetch.Calcular(true, true, agora.AddMinutes(2), agora, TimeSpan.FromMinutes(5)).Should().Be(new ContagemDoFetch("buscando...", 1));
    }
}
