using System.Diagnostics;
using System.IO;
using System.Windows;
using GitStation.App.Controles;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaDeWorktrees : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.worktrees";
    readonly GitAvancado _git;
    readonly AcoesGitAvancadas _acoes;
    readonly AcoesGit _protecao;
    readonly IServicoDeDialogos _dialogos;
    Projeto? _projeto;
    Projeto? _projetoPendente;
    bool _ocupada;

    public JanelaDeWorktrees(ContextoDeJanela contexto, GitAvancado git, AcoesGitAvancadas acoes, AcoesGit protecao,
        IServicoDeDialogos dialogos) : base(contexto)
    {
        (_git, _acoes, _protecao, _dialogos) = (git, acoes, protecao, dialogos);
        InitializeComponent();
    }

    public void Receber(object? parametro)
    {
        if (parametro is not Projeto projeto) return;
        if (_ocupada)
        {
            if (_projeto?.Caminho != projeto.Caminho) _projetoPendente = projeto;
            return;
        }
        if (_projeto?.Caminho != projeto.Caminho) Pastas.ItemsSource = null;
        _projeto = projeto;
        Title = Textos.Formatar("WorktreesTitulo", projeto.Nome);
        AtualizarAsync().SemEsperar();
    }

    protected override bool PodeFechar() => !_ocupada;

    void AoSelecionar(object sender, RoutedEventArgs e) => AtualizarAcoes();

    void AtualizarAcoes()
    {
        var selecionada = Pastas.SelectedItem as WorktreeGit;
        Caminho.Text = selecionada?.Caminho ?? Textos.Ler("WorktreesSelecione");
        Abrir.IsEnabled = !_ocupada && selecionada is not null;
        Bloquear.Texto = selecionada?.Bloqueada == true ? "Desbloquear" : "Bloquear";
        Bloquear.IsEnabled = !_ocupada && selecionada is { Principal: false };
        Remover.IsEnabled = !_ocupada && selecionada is { Principal: false, Bloqueada: false };
        Adicionar.IsEnabled = Atualizar.IsEnabled = !_ocupada;
    }

    async void AoAtualizar(object sender, RoutedEventArgs e) => await AtualizarAsync();

    async void AoAbrir(object sender, RoutedEventArgs e)
    {
        if (Pastas.SelectedItem is not WorktreeGit pasta) return;
        if (!Directory.Exists(pasta.Caminho))
        {
            await _dialogos.InformarAsync(Textos.Ler("WorktreesIndisponivel"), pasta.Caminho);
            return;
        }
        await _protecao.Proteger(() =>
        {
            using var processo = Process.Start(new ProcessStartInfo(pasta.Caminho) { UseShellExecute = true });
            return Task.CompletedTask;
        });
    }

    async void AoAdicionar(object sender, RoutedEventArgs e) => await AtualizarAsync(_acoes.AdicionarWorktreeAsync);

    async void AoBloquear(object sender, RoutedEventArgs e)
    {
        if (Pastas.SelectedItem is WorktreeGit { Principal: false } pasta)
            await AtualizarAsync(p => _acoes.BloquearWorktreeAsync(p, pasta));
    }

    async void AoRemover(object sender, RoutedEventArgs e)
    {
        if (Pastas.SelectedItem is WorktreeGit { Principal: false, Bloqueada: false } pasta)
            await AtualizarAsync(p => _acoes.RemoverWorktreeAsync(p, pasta));
    }

    async Task AtualizarAsync(Func<Projeto, Task<Erro?>>? acao = null)
    {
        if (_ocupada || _projeto is not { } projeto) return;
        var caminho = (Pastas.SelectedItem as WorktreeGit)?.Caminho;
        _ocupada = true;
        AtualizarAcoes();
        Estado.Text = Textos.Ler("Aguarde");
        try
        {
            await _protecao.Proteger(async () =>
            {
                var erro = acao is null ? null : await acao(projeto);
                var lista = await _git.WorktreesAsync(projeto.Caminho);
                if (lista.EhOk)
                {
                    Pastas.ItemsSource = lista.Valor;
                    Pastas.SelectedItem = lista.Valor.FirstOrDefault(p => p.Caminho == caminho)
                        ?? (lista.Valor.Count > 0 ? lista.Valor[0] : null);
                }
                Estado.Text = erro?.ToString() ?? (lista.EhOk ? Textos.Formatar("WorktreesContagem", lista.Valor.Count) : lista.Erro.ToString());
            });
        }
        finally
        {
            _ocupada = false;
            AtualizarAcoes();
            if (Estado.Text == Textos.Ler("Aguarde")) Estado.Text = Textos.Ler("WorktreesUseAtualizar");
            if (_projetoPendente is { } pendente)
            {
                _projetoPendente = null;
                Receber(pendente);
            }
        }
    }
}
