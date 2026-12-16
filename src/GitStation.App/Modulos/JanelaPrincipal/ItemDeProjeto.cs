using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Projetos;
using GitStation.Core.Estado;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Etiqueta pronta para a célula: texto e tom do tema.</summary>
public sealed record EtiquetaVisual(string Texto, TomDeCor Tom)
{
    public static EtiquetaVisual De(EtiquetaDoEstado etiqueta) => new(Localizar(etiqueta), etiqueta.Tom switch
    {
        TomDaEtiqueta.Amarelo => TomDeCor.Amarelo,
        TomDaEtiqueta.Vermelho => TomDeCor.Vermelho,
        TomDaEtiqueta.Azul => TomDeCor.Azul,
        TomDaEtiqueta.Verde => TomDeCor.Verde,
        _ => TomDeCor.Neutro,
    });

    static string Localizar(EtiquetaDoEstado etiqueta) => etiqueta.Tipo switch
    {
        TipoDeEtiquetaDoEstado.Alterado => Textos.Formatar(etiqueta.Quantidade == 1 ? "GradeAlterado" : "GradeAlterados", etiqueta.Quantidade),
        TipoDeEtiquetaDoEstado.NaoVersionado => Textos.Formatar(etiqueta.Quantidade == 1 ? "GradeNaoVersionado" : "GradeNaoVersionados", etiqueta.Quantidade),
        TipoDeEtiquetaDoEstado.Limpo => Textos.Ler("GradeLimpo"),
        TipoDeEtiquetaDoEstado.SemUpstream => Textos.Ler("GradeSemUpstream"),
        TipoDeEtiquetaDoEstado.UpstreamIndisponivel => Textos.Ler("GradeUpstreamIndisponivel"),
        TipoDeEtiquetaDoEstado.EmDia => Textos.Ler("GradeEmDia"),
        TipoDeEtiquetaDoEstado.Operacao when OperacoesEmAndamento.Tipo(etiqueta.Texto) is var tipo && tipo != TipoEmAndamento.Nenhuma
            => Textos.Formatar("GradeOperacaoEmAndamento", OperacoesEmAndamento.Nome(tipo).ToLowerInvariant()),
        _ => etiqueta.Texto,
    };

    /// <summary>As primeiras <paramref name="maximo"/> etiquetas e, se sobrar, uma "+N" neutra no lugar das outras.</summary>
    public static IReadOnlyList<EtiquetaVisual> Resumir(IReadOnlyList<EtiquetaVisual> etiquetas, int maximo) =>
        etiquetas.Count <= maximo ? etiquetas : [.. etiquetas.Take(maximo), new($"+{etiquetas.Count - maximo}", TomDeCor.Neutro)];
}

/// <summary>Uma linha da grade: o projeto, se está marcado e o que foi lido dele por último.</summary>
public sealed partial class ItemDeProjeto(Projeto projeto, TomDeCor tomDoGrupo, Action<ItemDeProjeto, bool> aoMarcar) : ObservableObject
{
    [ObservableProperty]
    bool _marcado;

    [ObservableProperty]
    SituacaoDoProjeto? _situacao;

    /// <summary>Grupo da lateral em que a linha aparece quando a grade está agrupada (o principal do projeto).</summary>
    [ObservableProperty]
    GrupoDaGrade? _grupo;

    [ObservableProperty]
    UltimoCommit? _ultimoCommit;

    /// <summary>"há 2 h · autor", calculado na leitura (o relógio é do ViewModel).</summary>
    [ObservableProperty]
    string _ultimoCommitDetalhe = "";

    /// <summary>Opção "Outros grupos na linha": etiqueta com os grupos do projeto além do principal (nula sem a opção ou sem outros).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemOutrosGrupos))]
    EtiquetaVisual? _outrosGrupos;

    [ObservableProperty]
    string? _dicaDosOutrosGrupos;

    bool _silencioso;

    public bool TemOutrosGrupos => OutrosGrupos is not null;

    public Projeto Projeto { get; } = projeto;

    public string UltimoCommitAssunto => UltimoCommit?.Assunto ?? "";

    public string? UltimoCommitDica => UltimoCommit is { } c ? $"{c.Hash[..Math.Min(10, c.Hash.Length)]} · {c.Autor} · {c.Data.ToLocalTime():g}{Environment.NewLine}{c.Assunto}" : null;

    public void DefinirUltimoCommit(UltimoCommit? commit, DateTimeOffset agora)
    {
        UltimoCommit = commit;
        UltimoCommitDetalhe = commit is null ? "" : $"{DataRelativa.Texto(commit.Data, agora)} · {commit.Autor}";
    }

    partial void OnUltimoCommitChanged(UltimoCommit? value)
    {
        OnPropertyChanged(nameof(UltimoCommitAssunto));
        OnPropertyChanged(nameof(UltimoCommitDica));
    }

    public string Nome => Projeto.Nome;

    public string Caminho => Projeto.Caminho;

    public TomDeCor TomDoGrupo { get; } = tomDoGrupo;

    public bool AguardandoSituacao => Situacao is null;

    public bool RequerAtencao => Situacao is { Estado: var estado } && (estado.Conflitos > 0 || estado.Falha.Length > 0 || estado.Operacao.Length > 0);

    public bool TemAlteracoes => Situacao is { } s && ApresentacaoDoEstado.TemAlteracoes(s.Estado);

    public bool Alterado => !RequerAtencao && TemAlteracoes;

    public bool Limpo => !AguardandoSituacao && !RequerAtencao && !TemAlteracoes;

    public SaudeDoProjeto Saude => RequerAtencao ? SaudeDoProjeto.Atencao : Alterado ? SaudeDoProjeto.Alterado : Limpo ? SaudeDoProjeto.Limpo : SaudeDoProjeto.Desconhecida;

    public string Branch => Situacao is { } s ? ApresentacaoDoEstado.TextoDaBranch(s.Estado) : "";

    public TipoDeBranch TipoDaBranch => Situacao is { } s ? ApresentacaoDoEstado.TipoDaBranch(s.Estado) : TipoDeBranch.Desconhecida;

    public string Versao => Situacao?.Versao ?? "";

    public IReadOnlyList<EtiquetaVisual> EtiquetasDeSituacao => Situacao is { } s ? [.. ApresentacaoDoEstado.Situacao(s.Estado).Select(EtiquetaVisual.De)] : [];

    /// <summary>
    /// O que cabe na célula Situação sem cortar, sem o "limpo": a grade só mostra o que pede atenção. A dica
    /// (<see cref="DicaDaSituacao"/>) mostra todas, inclusive o "limpo".
    /// </summary>
    public IReadOnlyList<EtiquetaVisual> EtiquetasResumidas => Situacao is { } s
        ? EtiquetaVisual.Resumir([.. ApresentacaoDoEstado.Situacao(s.Estado).Where(PedeAtencao).Select(EtiquetaVisual.De)], 2) : [];

    public string DicaDaSituacao => string.Join(" · ", EtiquetasDeSituacao.Select(e => e.Texto));

    /// <summary>Sem o "em dia", que é o estado normal: a célula fica vazia e a dica mostra o upstream.</summary>
    public IReadOnlyList<EtiquetaVisual> EtiquetasDeOrigin => Situacao is { } s
        ? [.. ApresentacaoDoEstado.Origin(s.Estado).Where(PedeAtencao).Select(EtiquetaVisual.De)] : [];

    static bool PedeAtencao(EtiquetaDoEstado etiqueta) => etiqueta.Tipo is not (TipoDeEtiquetaDoEstado.Limpo or TipoDeEtiquetaDoEstado.EmDia);

    public int Arquivos => Situacao is { } s ? ApresentacaoDoEstado.Arquivos(s.Estado) : 0;

    /// <summary>Vazio quando limpo.</summary>
    public string ArquivosTexto => Arquivos > 0 ? Arquivos.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";

    public string ArquivosDica => Situacao is { } s
        ? Textos.Formatar("GradeArquivosDica", s.Estado.Alteracoes, s.Estado.NaoVersionados, Arquivos)
        : "";

    public string Dica => Caminho;

    public bool Corresponde(string busca) =>
        busca.Length == 0 || Contem(Nome, busca) || Contem(Branch, busca) || Contem(Caminho, busca) || Contem(Versao, busca);

    /// <summary>Muda a marca sem avisar o dono (quando é ele quem está sincronizando).</summary>
    public void DefinirMarcado(bool valor)
    {
        _silencioso = true;
        Marcado = valor;
        _silencioso = false;
    }

    partial void OnMarcadoChanged(bool value)
    {
        if (!_silencioso) aoMarcar(this, value);
    }

    partial void OnSituacaoChanged(SituacaoDoProjeto? oldValue, SituacaoDoProjeto? newValue)
    {
        if (ChaveDe(oldValue) != ChaveDe(newValue))
        {
            ConsultaDePullRequest = null;
            PullRequestConsultadoEm = default;
        }
        OnPropertyChanged(string.Empty);
    }

    static bool Contem(string texto, string busca) =>
        BuscaDeComandos.Normalizar(texto).Contains(BuscaDeComandos.Normalizar(busca), StringComparison.Ordinal);
}
