using System.ComponentModel;
using System.Windows;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

/// <summary>
/// Texto vai para o Monaco; imagem, binário, conflito e erro ficam no painel clássico. Sem WebView2 Runtime, tudo fica no
/// clássico. Edição não gravada pergunta antes de trocar de arquivo ou fechar.
/// </summary>
public partial class JanelaDiff
{
    bool _monacoDisponivel = true;
    bool _fechando;

    void LigarMonaco(ServicoDiff servico, string repo, bool permiteEditar)
    {
        Monaco.Configurar(servico, repo);
        Monaco.PermiteEditar = permiteEditar;
        Monaco.AlterouArquivo += () => _ = RecarregarAsync();
        Monaco.PediuTecla += AoTeclaDoMonaco;
        Closing += AoFecharComEdicao;
    }

    async Task MostrarArquivoAsync(ArquivoAlterado arquivo)
    {
        if (!await ResolverEdicaoAsync()) return;
        if (arquivo.Tipo == TipoAlteracao.EmConflito || !_monacoDisponivel)
        {
            UsarClassico();
            await Painel.MostrarAsync(arquivo);
            return;
        }
        var carga = ++_cargaDoArquivo;
        var resultado = _revisoes is null
            ? await _servico.MontarLocalAsync(_repo, arquivo, _escopo)
            : await _servico.MontarRevisoesAsync(_repo, arquivo, _revisoes);
        if (carga != _cargaDoArquivo || !IsLoaded) return;
        if (!resultado.EhOk)
        {
            MostrarMensagem($"Não foi possível abrir o diff de {arquivo.Nome}: {resultado.Erro}");
            return;
        }
        if (resultado.Valor.Motivo == SemTexto.Nao)
        {
            // O WebView2 só inicia com o controle na tela.
            Monaco.Visibility = Visibility.Visible;
            Painel.Visibility = Visibility.Hidden;
            _monacoDisponivel = await Monaco.IniciarAsync();
            if (carga != _cargaDoArquivo) return;
            if (_monacoDisponivel)
            {
                Monaco.Mostrar(arquivo, resultado.Valor);
                return;
            }
        }
        UsarClassico();
        Painel.Mostrar(arquivo, resultado.Valor);
    }

    int _cargaDoArquivo;

    void UsarClassico()
    {
        _cargaDoArquivo++;
        Monaco.Limpar();
        Monaco.Visibility = Visibility.Collapsed;
        Painel.Visibility = Visibility.Visible;
    }

    /// <summary>Lista vazia, erro ou carregando: o aviso sai no painel clássico, que tem o texto centralizado.</summary>
    void MostrarMensagem(string mensagem)
    {
        UsarClassico();
        Painel.SemDiff(mensagem);
    }

    /// <summary>Verdadeiro se pode seguir: não havia edição, gravou ou o usuário aceitou descartar.</summary>
    async Task<bool> ResolverEdicaoAsync()
    {
        if (!Monaco.Sujo || Monaco.Arquivo is not { } arquivo) return true;
        var gravar = await _dialogos.ConfirmarAsync(new("Edição não gravada",
            $"Gravar as alterações de {arquivo.Caminho} antes de continuar? Com \"Não\", elas são descartadas.", []));
        return !gravar || await Monaco.SalvarAsync();
    }

    async void AoFecharComEdicao(object? sender, CancelEventArgs e)
    {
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
