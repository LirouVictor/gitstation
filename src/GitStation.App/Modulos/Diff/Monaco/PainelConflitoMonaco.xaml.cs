using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Conflito em três painéis no Monaco, como no TortoiseGit: em cima o que está entrando e o seu lado; embaixo o resultado editável. O resultado começa
/// com o que o Git juntou sozinho e uma linha de aviso por conflito. Os botões agem no conflito atual, e a escolha pode ser trocada.
/// </summary>
public partial class PainelConflitoMonaco : UserControl
{
    readonly PonteMonaco _ponte;
    int _carga;
    readonly PedidosDeTexto _pedidos = new();

    public PainelConflitoMonaco()
    {
        InitializeComponent();
        _ponte = new PonteMonaco(Area, Estado, this);
        _ponte.Pronto += EnviarOpcoes;
        _ponte.Recebeu += AoReceber;
        _ponte.Caiu += _pedidos.Falhar;
        Unloaded += (_, _) =>
        {
            _leituraDasOrigens.Cancelar();
            _ponte.Fechar();
        };
    }

    internal ArquivoEmConflito? Arquivo { get; private set; }

    /// <summary>O resultado foi editado desde que abriu (ou desde a última gravação).</summary>
    internal bool TemAlteracao { get; private set; }

    internal int Pendentes { get; private set; }

    /// <summary>Ctrl+S dentro do editor.</summary>
    internal event Action? PediuSalvar;

    internal Task<bool> IniciarAsync() => _ponte.IniciarAsync();

    internal Task<string> AvaliarAsync(string script) => _ponte.AvaliarAsync(script);

    /// <summary>Antes de abrir o editor.</summary>
    internal void LigarTemaDoEditor(ServicoDoTemaDoEditor? tema) => _ponte.TemaDoEditor = tema;

    /// <param name="codigo">Código XY do git status: diz se o arquivo existe em cada lado (blame e histórico).</param>
    internal void Mostrar(ArquivoEmConflito arquivo, string codigo = "UU")
    {
        Arquivo = arquivo;
        TemAlteracao = false;
        var lados = arquivo.Lados;
        var somenteLeitura = Textos.Ler("ConflitoSomenteLeitura");
        CabecalhoEntrando.Text = lados.TituloEntrando + (lados.DetalheEntrando.Length > 0 ? $"   •   {lados.DetalheEntrando}" : "") + "   •   " + somenteLeitura;
        BotaoEntrando.Texto = lados.UsarEntrando;
        BotaoEntrando.ToolTip = "Alt+2";
        BotaoAtual.Texto = lados.UsarAtual;
        BotaoAtual.ToolTip = "Alt+1";
        MenuDois.Header = Textos.Formatar("ConflitoPrimeiro", lados.TituloAtual) + " (Alt+3)";
        MenuDoisInvertido.Header = Textos.Formatar("ConflitoPrimeiro", lados.TituloEntrando);
        _pendentes = arquivo.Juncao.Conflitos.Count;
        _numero = 0;
        _total = arquivo.Juncao.Conflitos.Count;
        _escolha = null;
        CabecalhoAtual.Text = lados.TituloAtual + (lados.DetalheAtual.Length > 0 ? $"   •   {lados.DetalheAtual}" : "") + "   •   " + somenteLeitura;
        DefinirConsultas(codigo);
        // Onde cada conflito está nos painéis de cima, para revelá-lo ao navegar no resultado.
        var analise = AnaliseConflito.Analisar(arquivo.Atual, arquivo.Entrando, arquivo.Juncao.Resultado, arquivo.Juncao.Conflitos);
        var posicoes = analise.Pendentes.ToDictionary(p => p.Numero);
        _ponte.Enviar("conflito", new
        {
            Carga = ++_carga,
            arquivo.Caminho,
            Entrando = string.Join('\n', arquivo.Entrando),
            Atual = string.Join('\n', arquivo.Atual),
            Resultado = string.Join('\n', arquivo.Juncao.Resultado),
            Ancoras = analise.Ancoras.Select(a => new[] { a[AnaliseConflito.PainelEntrando], a[AnaliseConflito.PainelResultado] }),
            Conflitos = arquivo.Juncao.Conflitos.Select(c =>
            {
                var p = posicoes.GetValueOrDefault(c.Numero, new PosicaoConflito(c.Numero, -1, -1, 0, -1, 0));
                return new { c.Numero, c.Atual, c.Entrando, p.AtualIni, p.AtualLen, p.EntrandoIni, p.EntrandoLen };
            }),
            Rotulos = new { Atual = lados.TituloAtual, Entrando = lados.TituloEntrando },
            Opcoes = new[]
            {
                new[] { lados.UsarEntrando, "entrando", lados.CurtoEntrando }, new[] { lados.UsarAtual, "atual", lados.CurtoAtual },
                new[] { Textos.Formatar("ConflitoAmbosPrimeiro", lados.CurtoAtual), "atualDepois", Textos.Formatar("ConflitoAmbosEstado", lados.CurtoAtual) },
                new[] { Textos.Formatar("ConflitoAmbosPrimeiro", lados.CurtoEntrando), "entrandoDepois", Textos.Formatar("ConflitoAmbosEstado", lados.CurtoEntrando) },
            },
        });
        TrocarArquivoDaBase(arquivo);
        TrocarArquivoDasOrigens();
    }

    /// <summary>Linhas do resultado como estão no editor (sem quebra); o Core devolve o fim de linha do arquivo.</summary>
    internal async Task<IReadOnlyList<string>> LinhasDoResultadoAsync()
    {
        if (_ponte.Parou) throw new EditorParouException();
        var (numero, pedido) = _pedidos.Novo();
        _ponte.Enviar("pedirTexto", new { Pedido = numero });
        var texto = await pedido;
        return texto.Split('\n');
    }

    /// <summary>Depois de gravar: o que está na tela passa a ser o estado sem alteração.</summary>
    internal void Salvo() => _ponte.Enviar("salvo");

    internal void Ir(int passo) => _ponte.Enviar("navegar", new { Passo = passo });

    PreferenciasDaJanelaServico? _preferencias;
    bool _definindoChaves;

    /// <summary>As chaves são as mesmas do diff e ficam lembradas juntas.</summary>
    internal void LigarPreferencias(PreferenciasDaJanelaServico? preferencias)
    {
        _preferencias = preferencias;
        if (preferencias is null) return;
        _definindoChaves = true;
        ChaveRecolher.IsChecked = preferencias.Valor.RecolherDiff;
        ChaveEspacos.IsChecked = preferencias.Valor.IgnorarEspacosDiff;
        ChaveQuebrar.IsChecked = preferencias.Valor.QuebrarLinhasDiff;
        _definindoChaves = false;
        EnviarOpcoes();
    }

    void AoChave(object sender, RoutedEventArgs e)
    {
        // Checked dispara durante o InitializeComponent, antes de as outras chaves existirem.
        if (_definindoChaves || ChaveQuebrar is null) return;
        _preferencias?.Alterar(p => p with
        {
            RecolherDiff = ChaveRecolher.IsChecked == true,
            IgnorarEspacosDiff = ChaveEspacos.IsChecked == true,
            QuebrarLinhasDiff = ChaveQuebrar.IsChecked == true,
        });
        EnviarOpcoes();
    }

    void AoSoConflitos(object sender, RoutedEventArgs e) => EnviarOpcoes();

    void AoExibirPaineis(object sender, RoutedEventArgs e)
    {
        Cabecalhos.Visibility = ChavePaineis.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        AtualizarDicaDasOrigens();
        EnviarOpcoes();
        AtualizarBaseAsync().SemEsperar();
    }

    void EnviarOpcoes()
    {
        var soConflitos = ChaveSoConflitos.IsChecked;
        var mostrarPaineis = ChavePaineis.IsChecked;
        NavegacaoDeMudancas.IsEnabled = mostrarPaineis && !soConflitos;
        _ponte.Enviar("opcoes", new
        {
            Recolher = ChaveRecolher.IsChecked == true,
            IgnorarEspacos = ChaveEspacos.IsChecked == true,
            UmaColuna = false,
            Quebrar = ChaveQuebrar.IsChecked == true,
            SoConflitos = soConflitos,
            MostrarPaineis = mostrarPaineis,
        });
    }

    void AoSalvar(object sender, RoutedEventArgs e) => PediuSalvar?.Invoke();

    void AoDesfazer(object sender, RoutedEventArgs e) => Editar("desfazer");

    void AoRefazer(object sender, RoutedEventArgs e) => Editar("refazer");

    /// <summary>Desfazer e refazer agem no resultado; o foco volta para ele, então o Ctrl+Z seguinte já funciona lá.</summary>
    void Editar(string acao)
    {
        _ponte.Enviar(acao);
        _ponte.Focar();
    }

    internal void Desfazer() => Editar("desfazer");

    internal void Refazer() => Editar("refazer");


    void AoAnterior(object sender, RoutedEventArgs e) => Ir(-1);
    void AoMudancaAnterior(object sender, RoutedEventArgs e) => _ponte.Enviar("navegarMudanca", new { Passo = -1 });
    void AoProximaMudanca(object sender, RoutedEventArgs e) => _ponte.Enviar("navegarMudanca", new { Passo = 1 });

    void AoProximo(object sender, RoutedEventArgs e) => Ir(1);

    void AoEscolher(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string escolha }) Escolher(escolha);
    }

    /// <summary>Usa um lado (entrando, atual, atualDepois, entrandoDepois) no conflito atual e devolve o teclado ao resultado.</summary>
    internal void Escolher(string escolha)
    {
        _ponte.Enviar("escolher", new { Escolha = escolha });
        _ponte.Focar();
    }

    int _pendentes;
    int _numero;
    int _total;
    string? _escolha;

    /// <summary>A ficha diz em qual conflito os botões vão agir; o botão da escolha atual fica desligado.</summary>
    void AtualizarFicha()
    {
        var falta = _pendentes switch
        {
            0 => Textos.Ler("ConflitoTudoResolvido"),
            1 => Textos.Ler("ConflitoFaltaUm"),
            _ => Textos.Formatar("ConflitoFaltam", _pendentes),
        };
        TextoFicha.Text = _numero == 0 ? Textos.Ler("ConflitoSemConflitos") : Textos.Formatar("ConflitoContagem", _numero, _total, falta);
        BotaoEntrando.IsEnabled = _numero > 0 && _escolha != "entrando";
        BotaoAtual.IsEnabled = _numero > 0 && _escolha != "atual";
        BotaoDois.IsEnabled = _numero > 0;
        MenuDois.IsEnabled = _escolha != "atualDepois";
        MenuDoisInvertido.IsEnabled = _escolha != "entrandoDepois";
    }

    void AoReceber(string tipo, JsonElement m)
    {
        switch (tipo)
        {
            case "pendentes":
                Pendentes = m.GetProperty("total").GetInt32();
                TemAlteracao = m.GetProperty("sujo").GetBoolean();
                _pendentes = Pendentes;
                AtualizarFicha();
                break;
            case "conflitoAtual":
                _numero = m.GetProperty("numero").GetInt32();
                _total = m.GetProperty("total").GetInt32();
                _escolha = m.GetProperty("escolha").GetString();
                AtualizarFicha();
                break;
            case "largurasDaBase":
                ReceberLargurasDaBase(m);
                break;
            case "texto":
                _pedidos.Responder(m.GetProperty("pedido").GetInt32(), m.GetProperty("texto").GetString() ?? "");
                break;
            case "tecla" when m.GetProperty("tecla").GetString() == "Salvar":
                PediuSalvar?.Invoke();
                break;
        }
    }
}
