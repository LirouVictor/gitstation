using GitStation.App.Localizacao;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Diff de texto no editor do VS Code (Monaco, num WebView2). Lado direito editável na área de trabalho; aplicar, retirar e
/// descartar por trecho; chaves lembradas entre aberturas. A lógica (modelo, patch, gravação) continua no Core.
/// </summary>
public partial class PainelMonaco : UserControl
{
    ServicoDiff? _servico;
    string _repo = "";
    RevisoesDoDiff? _revisoes;
    EscopoDoDiff _escopo;
    ArquivoAlterado? _arquivo;
    ModeloDiff? _modelo;
    PreferenciasDaJanelaServico? _preferencias;
    bool _definindoChaves;
    int _carga;

    public PainelMonaco()
    {
        InitializeComponent();
        Unloaded += (_, _) => Fechar();
    }

    internal bool PermiteEditar { get; set; }

    /// <summary>O arquivo mudou no disco ou no índice (gravou, aplicou trecho): a janela recarrega a lista.</summary>
    internal event Action? AlterouArquivo;

    /// <summary>Tecla da janela que o WebView recebeu (F5, Ctrl+PgUp/PgDn).</summary>
    internal event Action<string>? PediuTecla;

    internal ModeloDiff? Modelo => _modelo;

    internal ArquivoAlterado? Arquivo => _arquivo;

    /// <summary>Há edição no lado direito que ainda não foi gravada.</summary>
    internal bool Sujo { get; private set; }

    internal void Configurar(ServicoDiff servico, string repo) => (_servico, _repo) = (servico, repo);

    internal void ConfigurarEscopoLocal(EscopoDoDiff escopo)
    {
        _escopo = escopo;
        _revisoes = null;
    }

    internal void ConfigurarRevisoes(RevisoesDoDiff revisoes) => _revisoes = revisoes;

    /// <summary>Esconde o "Mais" (Copiar patch): na prévia de um patch os lados não vêm do repositório.</summary>
    internal void SemCopiarPatch() => BotaoMais.Visibility = Visibility.Collapsed;

    internal void LigarPreferencias(PreferenciasDaJanelaServico? preferencias)
    {
        _preferencias = preferencias;
        if (preferencias is null) return;
        var p = preferencias.Valor;
        _definindoChaves = true;
        ChaveRecolher.IsChecked = p.RecolherDiff;
        ChaveEspacos.IsChecked = p.IgnorarEspacosDiff;
        ChaveUmaColuna.IsChecked = p.UmaColunaDiff;
        ChaveQuebrar.IsChecked = p.QuebrarLinhasDiff;
        _definindoChaves = false;
        EnviarOpcoes();
    }

    /// <summary>Configura esta janela para exibir os dois lados da ocorrência encontrada.</summary>
    internal void PrepararRealceDaBusca()
    {
        // A área de remoções em uma coluna é desenhada à parte e não recebe as decorações do editor original.
        // A busca também considera alterações só de espaço. Essas opções valem apenas para esta janela.
        _preferencias = null;
        _definindoChaves = true;
        ChaveEspacos.IsChecked = ChaveUmaColuna.IsChecked = false;
        _definindoChaves = false;
        EnviarOpcoes();
    }

    /// <summary>Mostra um arquivo de texto (o modelo já veio do Core, com <c>Motivo == SemTexto.Nao</c>).</summary>
    internal void Mostrar(ArquivoAlterado arquivo, ModeloDiff modelo, string? textoParaRealcar = null,
        CommitDasLinhas? trecho = null, string? chaveDaVista = null, (string Antes, string Depois)? rotulos = null)
    {
        (_arquivo, _modelo) = (arquivo, modelo);
        Sujo = false;
        Salvar.Visibility = Visibility.Collapsed;
        _mudancas = [];
        _atual = -1;
        _selecao = null;
        AtualizarOcorrencias(0, 0, false);
        var editavel = PodeEditar(modelo);
        CabecalhoEsq.Text = $"{rotulos?.Antes ?? RotuloEsquerdo()}   •   {Detalhe(modelo.Esquerda, modelo.Novo ? Textos.Ler("DiffNovoAntes") : null)}";
        CabecalhoDir.Text = $"{rotulos?.Depois ?? RotuloDireito()}   •   {Detalhe(modelo.Direita, modelo.Excluido ? Textos.Ler("DiffExcluido") : null)}"
            + (editavel ? "   •   " + Textos.Ler("DiffEditavel") : "");
        var aviso = NotasDiff.Aviso(modelo);
        if (modelo.Direita is { } dir && !editavel && PermiteEditarNaPasta && dir.FimDominante == ArquivoTexto.FimMisto)
            aviso = (Textos.Ler("MonacoFinsMisturados") + aviso).TrimEnd();
        Aviso.Text = aviso;
        Aviso.Visibility = aviso.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ConfigurarTrechos(arquivo);
        DefinirFicha(Textos.Ler("DiffComparando"));
        var crlf = (modelo.Direita ?? modelo.Esquerda)?.FimDominante == "CRLF";
        Enviar("mostrar", new
        {
            Carga = ++_carga, Caminho = arquivo.Caminho,
            Antes = new TextoMonaco(modelo.Esquerda), Depois = new TextoMonaco(modelo.Direita),
            Crlf = crlf, Editavel = editavel, TextoParaRealcar = textoParaRealcar, ChaveDaVista = chaveDaVista,
            HistoricoEsquerda = PediuHistoricoDeLinhas is not null && modelo.RevisaoEsquerda is not null,
            HistoricoDireita = PediuHistoricoDeLinhas is not null && modelo.RevisaoDireita is not null,
            LinhasIniciais = trecho is null ? null : new { Anterior = trecho.LinhaAnterior, Posterior = trecho.LinhaPosterior },
        });
        Ponte.DefinirVisibilidade(true);
    }

    /// <summary>Tira o diff da tela (troca de arquivo para imagem, erro, lista vazia).</summary>
    internal void Limpar()
    {
        (_arquivo, _modelo) = (null, null);
        AoAlterar(false);
        _mudancas = [];
        _atual = -1;
        _selecao = null;
        AtualizarOcorrencias(0, 0, false);
        _carga++;
        _ponte?.DefinirVisibilidade(false);
        _ponte?.Enviar("limpar");
    }

    internal void Navegar(int passo) => Enviar("navegar", new { Passo = passo });

    internal void Focar() => Enviar("focar");

    static string Detalhe(ArquivoTexto? arquivo, string? estado) =>
        estado ?? (arquivo is null ? "" : $"{arquivo.NomeCodificacao} {ArquivoTexto.NomeDoFim(arquivo.FimDominante)}");

    internal string RotuloEsquerdo() => _revisoes is { } r
        ? r.Stash ? Textos.Ler("DiffBaseStash") : r.Antes is null ? Textos.Ler("DiffPrimeiroPai") : r.IncluirAntes ? Textos.Formatar("DiffAntesDe", Encurtar(r.Antes)) : Encurtar(r.Antes)
        : _escopo == EscopoDoDiff.AreaDeTrabalho ? Textos.Ler("DiffStaging") : Textos.Ler("DiffUltimoCommit");

    internal string RotuloDireito() => _revisoes is { } r
        ? r.Stash ? $"Stash {Encurtar(r.Depois)}" : Encurtar(r.Depois)
        : _escopo == EscopoDoDiff.Staging ? Textos.Ler("DiffStaging") : Textos.Ler("DiffAreaTrabalho");

    static string Encurtar(string hash) => hash[..Math.Min(9, hash.Length)];

    bool PermiteEditarNaPasta => PermiteEditar && _revisoes is null && _escopo != EscopoDoDiff.Staging;

    /// <summary>O Monaco grava com um fim de linha só: arquivo com CRLF e LF misturados fica só leitura.</summary>
    bool PodeEditar(ModeloDiff modelo) => PermiteEditarNaPasta && modelo.Direita is { FimDominante: not ArquivoTexto.FimMisto };

    void DefinirFicha(string texto) => TextoFicha.Text = texto;

    void AoAnterior(object sender, RoutedEventArgs e) => Navegar(-1);

    void AoProxima(object sender, RoutedEventArgs e) => Navegar(1);

    void AoOcorrenciaAnterior(object sender, RoutedEventArgs e) => Enviar("navegarOcorrencia", new { Passo = -1 });

    void AoProximaOcorrencia(object sender, RoutedEventArgs e) => Enviar("navegarOcorrencia", new { Passo = 1 });

    void AtualizarOcorrencias(int indice, int total, bool limitada)
    {
        NavegacaoDaBusca.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
        OcorrenciaAnterior.IsEnabled = ProximaOcorrencia.IsEnabled = total > 1;
        FichaDaBusca.Text = total > 0 ? Textos.Formatar("MonacoOcorrencia", indice + 1, total, limitada ? "+" : "") : "";
        FichaDaBusca.ToolTip = limitada ? Textos.Ler("MonacoAte500") : null;
    }

    void AoChave(object sender, RoutedEventArgs e)
    {
        // Checked dispara durante o InitializeComponent, antes de as outras chaves existirem.
        if (_definindoChaves || ChaveQuebrar is null) return;
        _preferencias?.Alterar(p => p with
        {
            RecolherDiff = ChaveRecolher.IsChecked == true,
            IgnorarEspacosDiff = ChaveEspacos.IsChecked == true,
            UmaColunaDiff = ChaveUmaColuna.IsChecked == true,
            QuebrarLinhasDiff = ChaveQuebrar.IsChecked == true,
        });
        EnviarOpcoes();
    }

    void EnviarOpcoes() => Enviar("opcoes", new
    {
        Recolher = ChaveRecolher.IsChecked == true,
        IgnorarEspacos = ChaveEspacos.IsChecked == true,
        UmaColuna = ChaveUmaColuna.IsChecked == true,
        Quebrar = ChaveQuebrar.IsChecked == true,
    });
}
