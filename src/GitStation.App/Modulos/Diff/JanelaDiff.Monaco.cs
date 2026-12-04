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
    readonly LeituraDePrevia _leituraDaPrevia = new();
    (string? Caminho, string? Texto) _buscaNoDiff;

    void LigarMonaco(ServicoDiff servico, string repo, bool permiteEditar)
    {
        Monaco.Configurar(servico, repo);
        Monaco.PermiteEditar = permiteEditar;
        Monaco.AlterouArquivo += () => _ = RecarregarAsync();
        Monaco.PediuTecla += AoTeclaDoMonaco;
        Closing += AoFecharComEdicao;
        Closed += (_, _) =>
        {
            _carregamento++;
            InvalidarPrevia();
        };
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
        Monaco.Mostrar(arquivo, resultado.Valor, termo);
    }

    internal const string SemMonaco = "O diff precisa do Microsoft Edge WebView2 Runtime, que não foi encontrado.\n" +
        "Instale-o (go.microsoft.com/fwlink/p/?LinkId=2124703) ou escolha TortoiseGit ou WinMerge em Configurações > Git.";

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
        if (_descartando)
        {
            e.Cancel = true;
            return;
        }
        if (_fechando || !Monaco.Sujo) return;
        e.Cancel = true;
        if (!await ResolverEdicaoAsync()) return;
        _fechando = true;
        // Fechar dentro da volta do diálogo é ignorado pelo WPF (a janela ainda está saindo do Closing): fecha no próximo ciclo.
        _ = Dispatcher.BeginInvoke(Close, System.Windows.Threading.DispatcherPriority.Background);
    }

    void AoTeclaDoMonaco(string tecla)
    {
        if (tecla == "F5") _ = RecarregarAsync();
        else if (tecla == "ProximoArquivo") Lista.NavegarArquivo(1);
        else if (tecla == "ArquivoAnterior") Lista.NavegarArquivo(-1);
    }
}
