using System.IO;
using System.Windows;
using System.Windows.Input;
using Menage.Core.Diff;
using Wpf.Ui.Controls;

namespace Menage.App.Modulos.Diff;

/// <summary>Arquivos alterados à esquerda, diff do escolhido à direita. Abre sozinha, sem depender da janela principal.</summary>
public partial class JanelaDiff : FluentWindow
{
    const double LarguraAberta = 330;
    const double LarguraRecolhida = 54;

    readonly ServicoDiff _servico;
    readonly string _repo;
    readonly string? _arquivoInicial;
    readonly RevisoesDoDiff? _revisoes;
    readonly DialogosDiff _dialogos;
    readonly bool _somenteLeitura;
    bool _descartando;
    int _carregamento;
    EscopoDoDiff _escopo;

    public JanelaDiff(ServicoDiff servico, string repo, string? arquivoInicial = null, RevisoesDoDiff? revisoes = null, bool somenteLeitura = false)
    {
        (_servico, _repo, _arquivoInicial) = (servico, repo, arquivoInicial?.Replace('\\', '/'));
        _revisoes = revisoes;
        _somenteLeitura = somenteLeitura;
        _dialogos = new DialogosDiff(this);
        InitializeComponent();
        Title = Barra.Title = $"Alterações locais - {Path.GetFileName(repo.TrimEnd('\\', '/'))}";
        Animador = new AnimadorLista(ColunaLista, LarguraRecolhida, LarguraAberta);
        Animador.Terminou += Lista.AoMudarEstado;
        Painel.Configurar(servico, repo);
        EscolhaDeEscopo.SelectedIndex = 0;
        if (revisoes is not null)
        {
            EscopoLocal.Visibility = Visibility.Collapsed;
            Title = Barra.Title = $"Diff de revisões - {Path.GetFileName(repo)}";
            Lista.PermiteDescartar = false;
            Painel.ConfigurarRevisoes(revisoes);
        }
        Lista.Escolheu += a => _ = Painel.MostrarAsync(a);
        Lista.PediuDescartar += a => _ = DescartarAsync(a);
        Lista.PediuAtualizar += () => _ = RecarregarAsync();
        Lista.PediuRecolher += Animador.Alternar;
        Loaded += async (_, _) =>
        {
            Painel.Rolagem.LigarJanela(this);
            await RecarregarAsync(_arquivoInicial);
        };
        Closed += (_, _) => Painel.Rolagem.Dispose();
    }

    public AnimadorLista Animador { get; }

    public sealed class Fabrica(ServicoDiff servico)
    {
        public JanelaDiff Criar(string repo, string? arquivo = null) => new(servico, repo, arquivo);
        public JanelaDiff CriarPrevia(string repo, string arquivo) => new(servico, repo, arquivo, somenteLeitura: true);
        public JanelaDiff CriarRevisoes(string repo, RevisoesDoDiff revisoes, string? arquivo = null) => new(servico, repo, arquivo, revisoes);
    }

    public PainelDiff PainelDoDiff => Painel;

    public ListaArquivos ListaDeArquivos => Lista;

    /// <summary>Lê o git status de novo e mantém o arquivo escolhido, se ele ainda estiver alterado.</summary>
    public async Task RecarregarAsync(string? escolher = null)
    {
        var carga = ++_carregamento;
        var lista = _revisoes is null ? await _servico.ListarLocaisAsync(_repo, _escopo) : await _servico.ListarRevisoesAsync(_repo, _revisoes);
        if (carga != _carregamento) return;
        if (!lista.EhOk)
        {
            Lista.Definir([]);
            Painel.SemDiff($"Não foi possível ler as alterações: {lista.Erro}");
            return;
        }
        if (lista.Valor.Count == 0) Painel.SemDiff("Nenhum arquivo alterado neste escopo.");
        Lista.Definir(lista.Valor, escolher);
    }

    async void AoTrocarEscopo(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _revisoes is not null) return;
        _escopo = (EscopoDoDiff)EscolhaDeEscopo.SelectedIndex;
        Lista.PermiteDescartar = !_somenteLeitura && _escopo == EscopoDoDiff.Todas;
        AjudaDoEscopo.Visibility = !_somenteLeitura && !Lista.PermiteDescartar ? Visibility.Visible : Visibility.Collapsed;
        Painel.ConfigurarEscopoLocal(_escopo);
        Painel.SemDiff("Carregando alterações...");
        await RecarregarAsync();
    }

    async Task DescartarAsync(ArquivoAlterado arquivo)
    {
        if (_descartando || _revisoes is not null || _escopo != EscopoDoDiff.Todas) return;
        _descartando = true;
        try
        {
            if (arquivo.Tipo == TipoAlteracao.Novo)
            {
                await ExcluirNovoAsync(arquivo);
                return;
            }

            if (arquivo.Tipo == TipoAlteracao.EmConflito)
            {
                await _dialogos.InformarAsync("Descartar alterações", "Escolha um arquivo rastreado e sem conflito.");
                return;
            }

            var efeito = arquivo.Tipo == TipoAlteracao.Adicionado
                ? "O arquivo foi adicionado na staging e será removido do disco."
                : "As alterações locais e na staging serão substituídas pela versão do último commit.";
            var titulo = "Descartar alterações deste arquivo?";
            if (!await _dialogos.ConfirmarAsync(new Menage.Core.Interacao.Previa(titulo,
                $"{arquivo.Caminho}\n\n{efeito}", []))) return;

            var resultado = await _servico.DescartarAsync(_repo, arquivo);
            if (!resultado.EhOk) await _dialogos.MostrarErroAsync(resultado.Erro);
            await RecarregarAsync();
        }
        finally
        {
            _descartando = false;
        }
    }

    async Task ExcluirNovoAsync(ArquivoAlterado arquivo)
    {
        if (!await _dialogos.ConfirmarAsync(new Menage.Core.Interacao.Previa("Excluir arquivo novo?",
            $"{arquivo.Caminho}\n\nO Windows tentará mover apenas este arquivo para a Lixeira. Se ela não estiver disponível, cancele a exclusão permanente.", []))) return;

        var local = await _servico.LocalizarArquivoNovoAsync(_repo, arquivo);
        if (!local.EhOk)
        {
            await _dialogos.MostrarErroAsync(local.Erro);
            await RecarregarAsync();
            return;
        }

        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(local.Valor, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin, Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            await _dialogos.InformarAsync("Não foi possível excluir o arquivo", ex.Message);
        }
        await RecarregarAsync();
    }

    void AoTecla(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            _ = RecarregarAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.B && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Animador.Alternar();
            e.Handled = true;
        }
        else if (Painel.Tecla(e)) e.Handled = true;
    }
}
