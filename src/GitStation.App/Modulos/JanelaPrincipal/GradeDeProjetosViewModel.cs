using System.Collections.ObjectModel;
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

    /// <summary>F5 ou botão Atualizar: lê de novo, mesmo dentro do intervalo.</summary>
    [RelayCommand]
    public Task AtualizarAsync()
    {
        foreach (var item in _todos) item.PullRequestConsultadoEm = default;
        return LerAsync();
    }

    /// <summary>Janela voltou ao foco: só lê se passou o intervalo e não há operação nem leitura em curso.</summary>
    public Task AtualizarAoFocarAsync() =>
        _relogio.GetUtcNow() - _ultimaLeitura < IntervaloEntreLeituras ? Task.CompletedTask : LerAsync();

    /// <summary>Lê o estado de todos os projetos. Não faz nada durante uma operação (ela mesma pede a leitura ao terminar).</summary>
    public async Task LerAsync(IReadOnlyList<Projeto>? prioritarios = null)
    {
        if (_coordenador.EmAndamento || _encerrar.IsCancellationRequested) return;
        if (Lendo)
        {
            if (prioritarios is not null) _reler = true;
            return;
        }
        // Worktree criada ou removida (pelo app ou fora dele): o registro do git é relido sem processo; se mudou, a grade se
        // refaz e uma leitura completa já foi pedida por AoAlterarProjetos.
        _configuracao.ReleWorktrees();
        if (Lendo) return;
        Lendo = true;
        try
        {
            var todos = _todos.Select(i => i.Projeto).ToArray();
            if (prioritarios is { Count: > 0 })
            {
                var caminhos = prioritarios.Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
                await LerProjetosAsync([.. todos.Where(p => caminhos.Contains(p.Caminho))]);
                todos = [.. todos.Where(p => !caminhos.Contains(p.Caminho))];
            }
            await LerProjetosAsync(todos);
            _ultimaLeitura = _relogio.GetUtcNow();
            Lida?.Invoke();
            LerPullRequestsAsync().SemEsperar();
        }
        catch (OperationCanceledException) when (_encerrar.IsCancellationRequested)
        {
            // App fechando: a leitura foi interrompida de propósito.
        }
        finally
        {
            Lendo = false;
            if (_reler && !_encerrar.IsCancellationRequested)
            {
                _reler = false;
                LerAsync().SemEsperar();
            }
        }
    }

    async Task LerProjetosAsync(Projeto[] projetos)
    {
        if (projetos.Length == 0) return;
        var anteriores = new Dictionary<string, SituacaoDoProjeto>(_lidas, StringComparer.OrdinalIgnoreCase);
        var atuais = (await _leitor.LerTodosAsync(projetos, anteriores, _encerrar.Token)).ToDictionary(s => s.Projeto.Caminho, StringComparer.OrdinalIgnoreCase);
        foreach (var item in _todos)
            if (atuais.TryGetValue(item.Caminho, out var lida) && lida.Projeto.FonteDaVersao == item.Projeto.FonteDaVersao)
            {
                _lidas[item.Caminho] = lida;
                item.Situacao = lida;
            }
        if (!string.IsNullOrWhiteSpace(Busca)) Filtrar();
        else ContarGrupos();
        await LerUltimosCommitsAsync(projetos);
    }

    partial void OnBuscaChanged(string value) => Filtrar();

    void AoAlterarProjetos(object? origem, EventArgs e)
    {
        if (_sincronizando) return;
        if (_todos.Select(i => i.Projeto).SequenceEqual(ProjetosEWorktrees())) SincronizarMarcas();
        else
        {
            Reconstruir();
            if (Lendo) _reler = true;
            else LerAsync().SemEsperar();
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

    /// <summary>Só os projetos (não as worktrees), na ordem salva; as worktrees vêm logo depois do principal em <see cref="ComWorktrees"/>.</summary>
    IEnumerable<ItemDeProjeto> ProjetosNaOrdem()
    {
        var projetos = _todos.Where(i => !i.EhWorktree);
        if (_preferencias?.Valor.OrdemDosProjetos is not { Count: > 0 } ordem) return projetos;
        var posicoes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ordem.Count; i++)
            if (ordem[i] is { Length: > 0 } caminho) posicoes.TryAdd(caminho, i);
        return projetos.OrderBy(item => posicoes.GetValueOrDefault(item.Caminho, int.MaxValue));
    }

    internal void MoverProjeto(ItemDeProjeto item, MovimentoDeProjeto movimento)
    {
        if (_preferencias is null || item.EhWorktree) return;
        if (Agrupar)
        {
            MoverNoGrupo(item, movimento);
            return;
        }

        var ordem = ProjetosNaOrdem().ToList();
        var atual = ordem.FindIndex(i => i.Caminho.Equals(item.Caminho, StringComparison.OrdinalIgnoreCase));
        if (atual < 0) return;

        var destino = movimento switch
        {
            MovimentoDeProjeto.Inicio => 0,
            MovimentoDeProjeto.Cima => Math.Max(0, atual - 1),
            MovimentoDeProjeto.Baixo => Math.Min(ordem.Count - 1, atual + 1),
            _ => ordem.Count - 1,
        };
        MoverNaOrdem(ordem, atual, destino);
    }

    internal bool MoverProjeto(ItemDeProjeto item, ItemDeProjeto referencia, bool depois)
    {
        if (_preferencias is null || item == referencia || item.EhWorktree) return false;
        if (referencia.EhWorktree) referencia = _todos.First(i => !i.EhWorktree && i.Caminho.Equals(referencia.Projeto.WorktreeDe, StringComparison.OrdinalIgnoreCase));
        var ordem = ProjetosNaOrdem().ToList();
        var atual = ordem.IndexOf(item);
        var destino = ordem.IndexOf(referencia);
        if (atual < 0 || destino < 0) return false;
        return MoverNaOrdem(ordem, atual, destino + (depois ? 1 : 0) - (atual < destino ? 1 : 0));
    }

    bool MoverNaOrdem(List<ItemDeProjeto> ordem, int atual, int destino)
    {
        if (destino == atual || _preferencias is null) return false;
        var projeto = ordem[atual];
        ordem.RemoveAt(atual);
        ordem.Insert(destino, projeto);
        _preferencias.Alterar(p => p with { OrdemDosProjetos = [.. ordem.Select(i => i.Caminho)] });
        ReordenarLinhas();
        return true;
    }

    internal void RestaurarOrdem()
    {
        if (_preferencias?.Valor.OrdemDosProjetos is null) return;
        _preferencias.Alterar(p => p with { OrdemDosProjetos = null });
        ReordenarLinhas();
    }

    void ReordenarLinhas()
    {
        var visiveis = Visiveis.ToHashSet();
        var ordem = ComWorktrees(ProjetosNaOrdem(), Busca.Trim()).Where(visiveis.Contains).ToList();
        for (var i = 0; i < ordem.Count; i++)
        {
            var atual = Visiveis.IndexOf(ordem[i]);
            if (atual != i) Visiveis.Move(atual, i);
        }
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
