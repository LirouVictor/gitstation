using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

internal enum MovimentoDeProjeto { Inicio, Cima, Baixo, Fim }

/// <summary>
/// Linhas da grade: marcação (ligada a <see cref="IProjetos"/>), busca e leitura da situação. A leitura é local,
/// em segundo plano, nunca durante uma operação e, ao voltar o foco, no máximo a cada 5 s.
/// </summary>
public sealed partial class GradeDeProjetosViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan IntervaloEntreLeituras = TimeSpan.FromSeconds(5);

    readonly IProjetos _projetos;
    readonly IConfiguracaoDeProjetos _configuracao;
    readonly ILeitorDeSituacao _leitor;
    readonly CoordenadorDeOperacoes _coordenador;
    readonly TimeProvider _relogio;
    readonly PreferenciasDaJanelaServico? _preferencias;
    readonly IPreferenciasDeAparencia? _aparencia;
    readonly ILeitorDeUltimoCommit? _leitorDeCommits;
    readonly Dictionary<string, SituacaoDoProjeto> _lidas = new(StringComparer.OrdinalIgnoreCase);

    // Cancelado no Dispose: o git da leitura tem a pasta do projeto como pasta de trabalho e a prende enquanto roda.
    readonly CancellationTokenSource _encerrar = new();
    List<ItemDeProjeto> _todos = [];
    DateTimeOffset _ultimaLeitura = DateTimeOffset.MinValue;
    bool _sincronizando;
    bool _reler;
    bool _descobrindo;

    [ObservableProperty]
    string _busca = "";

    [ObservableProperty]
    bool _lendo;

    public GradeDeProjetosViewModel(
        IProjetos projetos, IConfiguracaoDeProjetos configuracao, ILeitorDeSituacao leitor, CoordenadorDeOperacoes coordenador,
        TimeProvider? relogio = null, PreferenciasDaJanelaServico? preferencias = null,
        IPreferenciasDeAparencia? aparencia = null, ILeitorDeUltimoCommit? leitorDeCommits = null,
        LeitorDePullRequest? leitorDePullRequests = null)
    {
        (_projetos, _configuracao, _leitor, _coordenador) = (projetos, configuracao, leitor, coordenador);
        _relogio = relogio ?? TimeProvider.System;
        _preferencias = preferencias;
        (_aparencia, _leitorDeCommits) = (aparencia, leitorDeCommits);
        _leitorDePullRequests = leitorDePullRequests;
        if (aparencia is not null)
        {
            AplicarAparencia(aparencia.Valor);
            aparencia.Alterado += AplicarAparencia;
        }
        Reconstruir();
        _projetos.Alterado += AoAlterarProjetos;
    }

    public ColecaoSincronizada<ItemDeProjeto> Visiveis { get; } = [];

    /// <summary>Projetos da grade; as worktrees, que ficam sob o principal, não contam.</summary>
    internal IEnumerable<ItemDeProjeto> PendenciasGit => _todos.Where(i => i.RequerAtencao);

    public int Total => _todos.Count(i => !i.EhWorktree);
    public bool SemProjetos => Total == 0;

    public bool TemFonteDeVersao => _todos.Any(i => i.Projeto.FonteDaVersao is not null);

    public int QuantidadeMarcada => _todos.Count(i => i.Marcado);

    /// <summary>Marcados que a busca esconde: continuam valendo, então o cabeçalho avisa.</summary>
    public int MarcadosForaDaBusca => _todos.Count(i => i.Marcado && !Visiveis.Contains(i));

    public bool TemMarcadosForaDaBusca => MarcadosForaDaBusca > 0;
    public string TextoForaDaBusca => Textos.Formatar("ForaDaBusca", MarcadosForaDaBusca);
    public string DicaDoLote => string.Join(Environment.NewLine, _todos.Where(i => i.Marcado)
        .Select(i => Visiveis.Contains(i) ? i.Nome : Textos.Formatar("ProjetoForaDaBusca", i.Nome)));

    public bool SemLinhas => Visiveis.Count == 0;

    public string TituloVazio => Busca.Trim().Length > 0 ? Textos.Formatar("NenhumResultadoProjeto", Busca.Trim()) : Textos.Ler("NenhumProjeto");

    public string DescricaoVazia => Busca.Trim().Length > 0
        ? Textos.Ler("LimparBusca")
        : Textos.Ler("AdicionarPrimeiroProjeto");

    /// <summary>Verdadeiro se todos os visíveis estão marcados; nulo se só alguns; falso se nenhum.</summary>
    public bool? TodosMarcados
    {
        get
        {
            var marcados = Visiveis.Count(i => i.Marcado);
            return Visiveis.Count > 0 && marcados == Visiveis.Count ? true : marcados == 0 ? false : null;
        }
    }

    public event Action? Lida;

    public void Dispose()
    {
        _encerrar.Cancel();
        _projetos.Alterado -= AoAlterarProjetos;
        if (_aparencia is not null) _aparencia.Alterado -= AplicarAparencia;
    }

    public void MarcarCaminhos(IReadOnlyList<string> caminhos)
    {
        var alvos = caminhos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _todos) _projetos.Marcar(item.Caminho, alvos.Contains(item.Caminho));
    }

    public void MarcarVisiveis(bool marcado)
    {
        _sincronizando = true;
        try
        {
            foreach (var item in Visiveis) _projetos.Marcar(item.Caminho, marcado);
        }
        finally
        {
            _sincronizando = false;
        }

        SincronizarMarcas();
    }

    [RelayCommand]
    void AlternarTodos() => MarcarVisiveis(TodosMarcados != true);

    [RelayCommand]
    public void LimparBusca() => Busca = "";

    /// <summary>Algum projeto bate com o texto (sem esperar a grade filtrar, que vem depois de uma pausa na digitação).</summary>
    public bool AlgumCorresponde(string busca) => _todos.Any(i => i.Corresponde(busca.Trim()));

    partial void OnBuscaChanged(string value) => Filtrar();

    void AoAlterarProjetos(object? origem, EventArgs e)
    {
        if (_sincronizando) return;
        if (_todos.Select(i => i.Projeto).SequenceEqual(ProjetosEWorktrees())) SincronizarMarcas();
        else
        {
            Reconstruir();
            if (!Lendo) LerAsync().SemEsperar();
            else if (!_descobrindo) _reler = true;
        }
    }

    void Reconstruir()
    {
        var ativos = ProjetosEWorktrees().Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var caminho in _lidas.Keys.Where(c => !ativos.Contains(c)).ToArray()) _lidas.Remove(caminho);
        var grupos = _configuracao.Catalogo.Grupos.ToDictionary(g => g.Id);
        MontarGrupos();
        _todos = [.. ProjetosEWorktrees().Select(p => NovoItem(p, grupos))];
        LigarWorktrees();
        MostrarOutrosGrupos();
        SincronizarMarcas();
        Filtrar();
        OnPropertyChanged(nameof(TemFonteDeVersao));
    }

    ItemDeProjeto NovoItem(Projeto p, Dictionary<string, GrupoDeProjetos> grupos)
    {
        var item = new ItemDeProjeto(p, TomDoGrupo(p, grupos), AoMarcarItem)
        {
            Grupo = GrupoDe(p), EhWorktree = p.EhWorktree && _projetos.Worktrees.Contains(p),
        };
        if (_lidas.TryGetValue(p.Caminho, out var lida) && lida.Projeto.FonteDaVersao == p.FonteDaVersao) item.Situacao = lida;
        return item;
    }

    void AoMarcarItem(ItemDeProjeto item, bool marcado)
    {
        _sincronizando = true;
        try
        {
            _projetos.Marcar(item.Caminho, marcado);
        }
        finally
        {
            _sincronizando = false;
        }

        OnPropertyChanged(nameof(TodosMarcados));
        OnPropertyChanged(nameof(QuantidadeMarcada));
        AvisarEscopoDoLote();
    }

    void SincronizarMarcas()
    {
        var marcados = _projetos.Marcados.Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _todos) item.DefinirMarcado(marcados.Contains(item.Caminho));
        OnPropertyChanged(nameof(TodosMarcados));
        OnPropertyChanged(nameof(QuantidadeMarcada));
        AvisarEscopoDoLote();
    }

    void Filtrar()
    {
        var busca = Busca.Trim();
        var alvo = ComWorktrees(ProjetosNaOrdem(), busca).ToList();
        if (!alvo.SequenceEqual(Visiveis)) Visiveis.Sincronizar(alvo);

        OnPropertyChanged(nameof(SemLinhas));
        OnPropertyChanged(nameof(TituloVazio));
        OnPropertyChanged(nameof(DescricaoVazia));
        OnPropertyChanged(nameof(TodosMarcados));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(SemProjetos));
        AvisarEscopoDoLote();
        ContarGrupos();
    }

    void AvisarEscopoDoLote()
    {
        OnPropertyChanged(nameof(MarcadosForaDaBusca));
        OnPropertyChanged(nameof(TemMarcadosForaDaBusca));
        OnPropertyChanged(nameof(TextoForaDaBusca));
        OnPropertyChanged(nameof(DicaDoLote));
    }

    public static TomDeCor TomDaFamilia(string familia) => familia switch
    {
        Familias.Web => TomDeCor.GrupoWeb,
        Familias.Framework => TomDeCor.GrupoFw,
        Familias.App => TomDeCor.GrupoApp,
        Familias.FrameworkTc => TomDeCor.GrupoTc,
        _ => TomDeCor.Destaque,
    };

    static TomDeCor TomDoGrupo(Projeto projeto, Dictionary<string, GrupoDeProjetos> grupos) =>
        grupos.TryGetValue(projeto.GrupoPrincipal, out var grupo) ? TomDaFamilia(grupo.Familia) : TomDeCor.Neutro;
}
