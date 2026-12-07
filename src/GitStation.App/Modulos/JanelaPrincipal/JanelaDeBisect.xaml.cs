using System.Windows;
using GitStation.App.Localizacao;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaDeBisect : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.painel-bisect";
    readonly GitAvancado _git;
    readonly AcoesGitAvancadas _acoes;
    readonly AcoesGit _protecao;
    readonly IServicoDeDialogos _dialogos;
    readonly SugestoesDeBranches _sugestoes;
    readonly JanelaDiff.Fabrica _diff;
    Projeto? _projeto;
    Projeto? _projetoPendente;
    EstadoDoBisect? _estado;
    bool _ocupada;

    public JanelaDeBisect(ContextoDeJanela contexto, GitAvancado git, AcoesGitAvancadas acoes, AcoesGit protecao,
        IServicoDeDialogos dialogos, SugestoesDeBranches sugestoes, JanelaDiff.Fabrica diff) : base(contexto)
    {
        (_git, _acoes, _protecao, _dialogos, _sugestoes, _diff) = (git, acoes, protecao, dialogos, sugestoes, diff);
        InitializeComponent();
        Activated += (_, _) => { if (IsLoaded) AtualizarAsync().SemEsperar(); };
    }

    public void Receber(object? parametro)
    {
        if (parametro is not Projeto projeto) return;
        if (_ocupada)
        {
            if (_projeto?.Caminho != projeto.Caminho) _projetoPendente = projeto;
            return;
        }
        if (_projeto?.Caminho != projeto.Caminho)
        {
            Boa.ItemsSource = Ruim.ItemsSource = null;
            Boa.Text = "";
            Ruim.Text = "HEAD";
            _estado = null;
            Inicio.Visibility = EmTeste.Visibility = Visibility.Collapsed;
        }
        _projeto = projeto;
        Title = $"Bisect · {projeto.Nome}";
        AtualizarAsync().SemEsperar();
    }

    protected override bool PodeFechar() => !_ocupada;

    void AoFechar(object sender, RoutedEventArgs e) => Close();
    async void AoBom(object sender, RoutedEventArgs e) => await AplicarAsync(PassoDoBisect.Bom);
    async void AoRuim(object sender, RoutedEventArgs e) => await AplicarAsync(PassoDoBisect.Ruim);
    async void AoPular(object sender, RoutedEventArgs e) => await AplicarAsync(PassoDoBisect.Pular);

    async void AoIniciar(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Boa.Text) || string.IsNullOrWhiteSpace(Ruim.Text))
        {
            Status.Text = Textos.Ler("BisectInformeRevisoes");
            return;
        }
        await AplicarAsync(PassoDoBisect.Iniciar);
    }

    async void AoEncerrar(object sender, RoutedEventArgs e)
    {
        var projeto = _projeto;
        if (!_ocupada && await _dialogos.ConfirmarAsync(new(Textos.Ler("BisectConfirmarEncerramento"),
            Textos.Ler("BisectVoltarAoInicio"), [])) && _projeto == projeto)
            await AplicarAsync(PassoDoBisect.Encerrar);
    }

    async void AoVerDiff(object sender, RoutedEventArgs e)
    {
        if (_projeto is { } projeto && _estado is { } estado)
            await _protecao.Proteger(() => _diff.AbrirAsync(new(projeto.Caminho, Revisoes: new(estado.PrimeiroRuim ?? estado.Hash)), this));
    }

    Task AplicarAsync(PassoDoBisect passo)
    {
        var revisao = _estado?.Hash;
        return AtualizarAsync(p => _acoes.ExecutarBisectAsync(p, passo, Boa.Text.Trim(), Ruim.Text.Trim(), revisao));
    }

    async Task AtualizarAsync(Func<Projeto, Task<Erro?>>? acao = null)
    {
        if (_ocupada || _projeto is not { } projeto) return;
        _ocupada = true;
        Inicio.IsEnabled = EmTeste.IsEnabled = false;
        Status.Text = acao is null ? Textos.Ler("BisectConsultandoRevisao") : Textos.Ler("BisectAtualizando");
        try
        {
            await _protecao.Proteger(async () =>
            {
                var erro = acao is null ? null : await acao(projeto);
                var leitura = await _git.LerBisectAsync(projeto.Caminho);
                if (!leitura.EhOk)
                {
                    Status.Text = leitura.Erro.ToString();
                    return;
                }
                _estado = leitura.Valor;
                MostrarEstado();
                if (erro is not null) Status.Text = erro.ToString();
                if (_estado is null && Boa.ItemsSource is null)
                    Boa.ItemsSource = Ruim.ItemsSource = await _sugestoes.RevisoesAsync([projeto]);
            });
        }
        finally
        {
            _ocupada = false;
            Inicio.IsEnabled = EmTeste.IsEnabled = true;
            if (_projetoPendente is { } pendente)
            {
                _projetoPendente = null;
                Receber(pendente);
            }
        }
    }

    void MostrarEstado()
    {
        Inicio.Visibility = _estado is null ? Visibility.Visible : Visibility.Collapsed;
        EmTeste.Visibility = _estado is null ? Visibility.Collapsed : Visibility.Visible;
        if (_estado is not { } estado)
        {
            Status.Text = "";
            return;
        }
        Etapa.Text = estado.PrimeiroRuim is null ? Textos.Ler("BisectCommitEmTeste") : Textos.Ler("BisectPrimeiroCommitRuim");
        Assunto.Text = estado.Assunto;
        Hash.Text = estado.PrimeiroRuim ?? estado.Hash;
        Resultados.Visibility = estado.PrimeiroRuim is null ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = estado.PrimeiroRuim is not null ? Textos.Ler("BisectRevisarResultado")
            : estado.Candidatos is { } total ? Textos.Formatar("BisectCommitsNoIntervalo", total)
            : Textos.Ler("BisectInvestigacaoContinua");
    }
}
