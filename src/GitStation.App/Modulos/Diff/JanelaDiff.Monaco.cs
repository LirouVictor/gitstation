using System.ComponentModel;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

/// <summary>
/// Texto vai para o Monaco; imagem, binário e avisos ficam na prévia. Edição não gravada pergunta antes de trocar de arquivo
/// ou fechar.
/// </summary>
public partial class JanelaDiff
{
    bool _fechando;
    bool _confirmandoFechamento;
    bool _fechada;
    Window? _donaAguardandoFechamento;
    readonly LeituraDePrevia _leituraDaPrevia = new();
    (string? Caminho, string? Texto) _buscaNoDiff;

    void LigarMonaco(ServicoDiff servico, string repo, bool permiteEditar)
    {
        Monaco.Configurar(servico, repo);
        Monaco.PermiteEditar = permiteEditar;
        Monaco.AlterouArquivo += () => RecarregarAsync().SemEsperar();
        Monaco.PediuTecla += AoTeclaDoMonaco;
        Closing += AoFecharComEdicao;
        Loaded += LigarFechamentoDaDona;
        Closed += (_, _) =>
        {
            _fechada = true;
            _carregamento++;
            InvalidarPrevia();
        };
    }

    void LigarFechamentoDaDona(object sender, RoutedEventArgs e)
    {
        Loaded -= LigarFechamentoDaDona;
        if (Owner is not { } dona) return;
        // O fechamento implícito do WPF pula o Closing da filha e retém a borda no evento de tema do WPF UI.
        dona.Closing += AoFecharDona;
        Closed += (_, _) => dona.Closing -= AoFecharDona;
    }

    void AoFecharDona(object? sender, CancelEventArgs e)
    {
        if (e.Cancel || _fechada || sender is not Window dona || Owner != dona) return;
        if (!_confirmandoFechamento && !_descartando)
        {
            _donaAguardandoFechamento = dona;
            try { Close(); }
            finally { _donaAguardandoFechamento = null; }
        }
        e.Cancel = !_fechada;
    }

    async Task MostrarArquivoAsync(ArquivoAlterado arquivo)
    {
        var carga = ++_cargaDoArquivo;
        _leituraDaPrevia.Cancelar();
        var podeMostrar = await ResolverEdicaoAsync();
        if (carga != _cargaDoArquivo || !IsLoaded || Lista.Selecionado != arquivo) return;
        if (!podeMostrar)
        {
            Lista.VoltarPara(Monaco.Arquivo?.Caminho);
            return;
        }
        if (arquivo.Tipo == TipoAlteracao.EmConflito)
        {
            MostrarMensagem(Textos.Ler("DiffArquivoEmConflito"));
            return;
        }
        await _leituraDaPrevia.LerAsync(cancelar => CarregarPreviaAsync(arquivo, cancelar));
    }

    async Task CarregarPreviaAsync(ArquivoAlterado arquivo, CancellationToken cancelar)
    {
        var resultado = _revisoes is null
            ? await _servico.MontarLocalAsync(_repo, arquivo, _escopo, cancelar)
            : await _servico.MontarRevisoesAsync(_repo, arquivo, _revisoes, cancelar);
        if (cancelar.IsCancellationRequested || !IsLoaded || Lista.Selecionado != arquivo) return;
        if (!resultado.EhOk)
        {
            MostrarMensagem(Textos.Formatar("DiffErroAbrir", arquivo.Nome, resultado.Erro));
            return;
        }
        if (resultado.Valor.Motivo != SemTexto.Nao)
        {
            MostrarPrevia();
            Previa.Mostrar(resultado.Valor, Monaco.RotuloEsquerdo(), Monaco.RotuloDireito());
            return;
        }
        // O WebView2 só inicia com o controle na tela.
        Monaco.Visibility = Visibility.Visible;
        Previa.Visibility = Visibility.Hidden;
        var iniciou = await Monaco.IniciarAsync();
        if (cancelar.IsCancellationRequested || !IsLoaded || Lista.Selecionado != arquivo) return;
        if (!iniciou)
        {
            MostrarMensagem(SemMonaco);
            return;
        }
        var termo = _buscaNoDiff.Caminho is { } caminho && (arquivo.Caminho == caminho || arquivo.Antigo == caminho)
            ? _buscaNoDiff.Texto : null;
        var chaveDaVista = _diffDosMarcados ? System.IO.Path.Combine(_repo, arquivo.Caminho) : null;
        Monaco.Mostrar(arquivo, resultado.Valor, termo, chaveDaVista: chaveDaVista);
    }

    internal static string SemMonaco => Textos.Ler("DiffSemWebView");

    int _cargaDoArquivo;

    void InvalidarPrevia()
    {
        _cargaDoArquivo++;
        _leituraDaPrevia.Cancelar();
    }

    void MostrarPrevia()
    {
        InvalidarPrevia();
        Monaco.Visibility = Visibility.Collapsed;
        Previa.Visibility = Visibility.Visible;
        Monaco.Limpar();
    }

    /// <summary>Lista vazia, erro ou carregando: o aviso sai centralizado, no lugar do diff.</summary>
    void MostrarMensagem(string mensagem)
    {
        MostrarPrevia();
        Previa.MostrarMensagem(mensagem);
    }
    /// <summary>Verdadeiro se pode seguir: não havia edição, gravou ou o usuário aceitou descartar.</summary>
    async Task<bool> ResolverEdicaoAsync()
    {
        if (!Monaco.Sujo || Monaco.Arquivo is not { } arquivo) return true;
        var resposta = await _dialogos.GravarEdicaoAsync(arquivo.Caminho);
        if (resposta is null) return false;
        if (resposta.Value) return await Monaco.SalvarAsync();
        Monaco.Limpar();
        return true;
    }

    async void AoFecharComEdicao(object? sender, CancelEventArgs e)
    {
        if (_descartando || _confirmandoFechamento)
        {
            e.Cancel = true;
            return;
        }
        if (_fechando || !Monaco.Sujo) return;
        e.Cancel = true;
        var dona = _donaAguardandoFechamento;
        _confirmandoFechamento = true;
        try
        {
            if (!await ResolverEdicaoAsync()) return;
            _fechando = true;
            // O WPF precisa sair do Closing antes de repetir Close, inclusive quando o diálogo responde de imediato.
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (!_fechada) Close();
                if (_fechada && dona is not null && PresentationSource.FromVisual(dona) is not null) dona.Close();
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        finally
        {
            _confirmandoFechamento = false;
        }
    }

    void AoTeclaDoMonaco(string tecla)
    {
        if (tecla == "F5") RecarregarAsync().SemEsperar();
        else if (tecla == "ProximoArquivo") Lista.NavegarArquivo(1);
        else if (tecla == "ArquivoAnterior") Lista.NavegarArquivo(-1);
    }
}
