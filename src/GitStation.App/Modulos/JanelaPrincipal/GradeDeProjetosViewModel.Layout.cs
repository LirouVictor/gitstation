using System.ComponentModel;
using GitStation.App.Controles;
using GitStation.Core.Estado;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Opções de layout da grade (Configurações &gt; Aparência), como agrupar pelos grupos da lateral, e o último commit de cada
/// projeto para a coluna "Último commit". O último commit é lido depois da situação, em paralelo e fora da tela: a situação
/// aparece no mesmo tempo de antes.
/// </summary>
public sealed partial class GradeDeProjetosViewModel
{
    Dictionary<string, GrupoDaGrade> _grupos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"3 marcados", o contador da barra de ações flutuante.</summary>
    public string TextoDosMarcados => QuantidadeMarcada == 1 ? Localizacao.Textos.Ler("BarraFlutuanteMarcado") : Localizacao.Textos.Formatar("BarraFlutuanteMarcados", QuantidadeMarcada);

    /// <summary>Saúde de cada projeto pela última leitura (caminho → limpo, alterado, atenção), para a lateral somar por grupo.</summary>
    public IReadOnlyDictionary<string, SaudeDoProjeto> Saude() =>
        _todos.Where(i => i.Saude != SaudeDoProjeto.Desconhecida).ToDictionary(i => i.Caminho, i => i.Saude, StringComparer.OrdinalIgnoreCase);

    /// <summary>Projetos com stash guardado pela última leitura, para o cartão da lateral.</summary>
    public IReadOnlyList<(Projeto Projeto, StashesDoProjeto Stashes)> Stashes() =>
        [.. _todos.Where(i => i.Situacao?.Estado.Stashes is not null).Select(i => (i.Projeto, i.Situacao!.Estado.Stashes!))];

    /// <summary>Projetos com branch para limpar (upstream apagado, backup antigo) pela última leitura.</summary>
    public IReadOnlyList<(Projeto Projeto, BranchesSobrando Branches)> ParaLimpar() =>
        [.. _todos.Where(i => i.Situacao?.Estado.ParaLimpar is { Total: > 0 }).Select(i => (i.Projeto, i.Situacao!.Estado.ParaLimpar!))];

    /// <summary>Opção "Agrupar projetos por grupo".</summary>
    public bool Agrupar { get; private set; }

    /// <summary>Opção "Outros grupos na linha".</summary>
    public bool OutrosGruposNaLinha { get; private set; }

    public IReadOnlyCollection<GrupoDaGrade> Grupos => _grupos.Values;

    /// <summary>Linhas que a grade ocupa (para a altura da Saída): agrupada, cada cabeçalho conta como uma e grupo recolhido não mostra as dele.</summary>
    public int LinhasEquivalentes => !Agrupar ? Visiveis.Count
        : Visiveis.GroupBy(i => i.Grupo).Sum(g => 1 + (g.Key is { Expandido: false } ? 0 : g.Count()));

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(QuantidadeMarcada)) base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(TextoDosMarcados)));
    }

    void AplicarAparencia(PreferenciasDeAparencia p)
    {
        if (Agrupar != p.AgruparProjetosPorGrupo)
        {
            Agrupar = p.AgruparProjetosPorGrupo;
            OnPropertyChanged(nameof(Agrupar));
            OnPropertyChanged(nameof(LinhasEquivalentes));
        }

        if (OutrosGruposNaLinha != p.OutrosGruposNaLinha)
        {
            OutrosGruposNaLinha = p.OutrosGruposNaLinha;
            OnPropertyChanged(nameof(OutrosGruposNaLinha));
            MostrarOutrosGrupos();
        }
    }

    /// <summary>Um <see cref="GrupoDaGrade"/> por grupo da lateral, na ordem dela; "Sem grupo" no fim. Guarda o recolhido entre reconstruções.</summary>
    void MontarGrupos()
    {
        var tons = BarraLateralViewModel.TonsDosGrupos(_configuracao.Catalogo.Grupos);
        var novos = new Dictionary<string, GrupoDaGrade>(StringComparer.OrdinalIgnoreCase);
        var ordem = 0;
        foreach (var grupo in _configuracao.Catalogo.Grupos)
            novos.TryAdd(grupo.Id, Novo(grupo.Id, _configuracao.Catalogo.NomeDoGrupo(grupo.Id), tons[grupo.Id], ordem++));
        novos[GruposEspeciais.SemGrupo] = Novo(GruposEspeciais.SemGrupo, _configuracao.Catalogo.NomeDoGrupo(GruposEspeciais.SemGrupo), TomDeCor.Neutro, int.MaxValue);
        foreach (var antigo in _grupos.Values) antigo.PropertyChanged -= AoMudarGrupo;
        _grupos = novos;

        GrupoDaGrade Novo(string id, string nome, TomDeCor tom, int posicao)
        {
            var grupo = new GrupoDaGrade(id, nome, tom, posicao) { Expandido = !_grupos.TryGetValue(id, out var antigo) || antigo.Expandido };
            grupo.PropertyChanged += AoMudarGrupo;
            return grupo;
        }
    }

    /// <summary>
    /// Um projeto pode estar em vários grupos, mas a grade agrupada o mostra só no principal: a etiqueta diz em quais outros ele
    /// também está, na ordem da lateral e na cor do primeiro deles.
    /// </summary>
    void MostrarOutrosGrupos()
    {
        var catalogo = _configuracao.Catalogo;
        var tons = BarraLateralViewModel.TonsDosGrupos(catalogo.Grupos);
        foreach (var item in _todos)
        {
            var outros = !OutrosGruposNaLinha ? [] : catalogo.Grupos
                .Where(g => !string.Equals(g.Id, item.Projeto.GrupoPrincipal, StringComparison.OrdinalIgnoreCase)
                            && item.Projeto.Grupos.Contains(g.Id, StringComparer.OrdinalIgnoreCase))
                .ToList();
            item.OutrosGrupos = outros.Count == 0 ? null : new EtiquetaVisual(
                outros.Count == 1 ? Localizacao.Textos.Formatar("OutrosGruposUm", outros[0].Nome) : Localizacao.Textos.Formatar("OutrosGruposVarios", outros.Count),
                tons.GetValueOrDefault(outros[0].Id, TomDeCor.Neutro));
            item.DicaDosOutrosGrupos = outros.Count == 0 ? null : Localizacao.Textos.Formatar("OutrosGruposDica", string.Join(", ", outros.Select(g => g.Nome)));
        }
    }

    GrupoDaGrade GrupoDe(Projeto projeto) =>
        _grupos.TryGetValue(projeto.GrupoPrincipal, out var grupo) ? grupo : _grupos[GruposEspeciais.SemGrupo];

    void AoMudarGrupo(object? origem, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GrupoDaGrade.Expandido)) OnPropertyChanged(nameof(LinhasEquivalentes));
    }

    void ContarGrupos()
    {
        var porGrupo = Visiveis.ToLookup(i => i.Grupo);
        foreach (var grupo in _grupos.Values)
        {
            var itens = porGrupo[grupo].Where(i => !i.EhWorktree).ToList();
            grupo.Contar(itens.Count, itens.Count(i => i.TemAlteracoes));
        }

        OnPropertyChanged(nameof(LinhasEquivalentes));
    }

    async Task LerUltimosCommitsAsync(Projeto[] projetos)
    {
        if (_leitorDeCommits is null || projetos.Length == 0) return;
        var caminhos = projetos.Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var itens = _todos.Where(i => caminhos.Contains(i.Caminho)).ToArray();
        var pendentes = itens.Where(i => i.UltimoCommit is not { } commit || commit.Hash != i.Situacao?.Estado.Oid).ToArray();
        var consultar = pendentes.Select(i => i.Projeto).ToArray();
        IReadOnlyDictionary<string, UltimoCommit>? lidos = null;
        try
        {
            if (consultar.Length > 0) lidos = await _leitorDeCommits.LerTodosAsync(consultar, _encerrar.Token);
        }
        catch (OperationCanceledException) when (_encerrar.IsCancellationRequested) { return; }
        var agora = _relogio.GetUtcNow();
        foreach (var item in itens)
            item.DefinirUltimoCommit(item.UltimoCommit is { } commit && commit.Hash == item.Situacao?.Estado.Oid
                ? commit : lidos?.GetValueOrDefault(item.Caminho), agora);
    }

    /// <summary>Agrupada, subir e descer trocam com o vizinho do mesmo grupo (é o que se vê na tela).</summary>
    internal void MoverNoGrupo(ItemDeProjeto item, MovimentoDeProjeto movimento)
    {
        var doGrupo = ProjetosNaOrdem().Where(i => i.Grupo == item.Grupo).ToList();
        var atual = doGrupo.IndexOf(item);
        if (atual < 0) return;
        var (referencia, depois) = movimento switch
        {
            MovimentoDeProjeto.Inicio => (doGrupo[0], false),
            MovimentoDeProjeto.Cima => (doGrupo[Math.Max(0, atual - 1)], false),
            MovimentoDeProjeto.Baixo => (doGrupo[Math.Min(doGrupo.Count - 1, atual + 1)], true),
            _ => (doGrupo[^1], true),
        };
        MoverProjeto(item, referencia, depois);
    }
}
