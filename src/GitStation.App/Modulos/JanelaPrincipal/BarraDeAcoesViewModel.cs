using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Controles;
using GitStation.Core.Comandos;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Sync;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Como uma pílula da barra se liga ao catálogo: o comando principal, ou os do menu.</summary>
public sealed record DefinicaoDePilula(
    string Texto, string Icone, TomDeCor Tom, string? IdPrincipal, IReadOnlyList<string>? IdsDoMenu = null, bool Destaque = false, string? Dica = null)
{
    /// <summary>O que a tela mostra. <see cref="Texto"/> é o identificador gravado na ordem da barra e nos ícones personalizados.</summary>
    public string Rotulo => Texto switch
    {
        SyncEmLote.NomeDaAcao => Textos.Ler("ComandoPullComStash"),
        OrganizacaoDaBarra.Obrigatoria => Textos.Ler("InterfaceMais"),
        "Comparar" => Textos.Ler("BranchesCompararCurto"),
        _ => Texto,
    };

    public static string RotuloDe(string texto) => new DefinicaoDePilula(texto, "", default, null).Rotulo;
}

/// <summary>Um item do menu de uma pílula, com o motivo quando está apagado.</summary>
public sealed record ItemDeMenu(IComando Comando, string? Motivo)
{
    public bool Habilitado => Motivo is null;
}

/// <summary>Uma pílula pronta para a tela. <see cref="Motivo"/> não nulo = apagada, com esse texto como dica.</summary>
public sealed partial class AcaoDaBarra(DefinicaoDePilula definicao) : ObservableObject
{
    [ObservableProperty]
    string? _motivo;

    [ObservableProperty]
    IComando? _principal;

    [ObservableProperty]
    IReadOnlyList<ItemDeMenu> _menu = [];

    public DefinicaoDePilula Definicao { get; } = definicao;

    public bool TemMenu => Definicao.IdsDoMenu is not null;

    public bool Habilitada => Motivo is null;
}

/// <summary>
/// As pílulas da barra de ações. Tudo vem do catálogo; o que ainda não existe ou não pode rodar agora
/// fica apagado, com o motivo na dica.
/// </summary>
public sealed class BarraDeAcoesViewModel : IDisposable
{
    // Cor do ícone por tipo, com as cores do logo: trazer em azul, gravar (Commit) em verde-água, enviar
    // (Push) na cor principal, mexer em branches (Checkout, Cherry-pick, Branch) em roxo e guardar (Stash) em amarelo.
    public static readonly IReadOnlyList<DefinicaoDePilula> Definicoes =
    [
        new("Fetch", "ArrowSync", TomDeCor.Azul, "git.fetch"),
        new("Pull", "ArrowDownload", TomDeCor.Azul, "git.pull", ["git.pull", "git.pull-rebase"]),
        new(SyncEmLote.NomeDaAcao, "ArrowSyncCircle", TomDeCor.Azul, SyncEmLote.IdDaAcao,
            Dica: Textos.Ler("BarraSyncDica")),
        new("Checkout", "ArrowSwap", TomDeCor.Roxo, "git.checkout"),
        new("Commit", "Checkmark", TomDeCor.Verde, "git.commit"),
        new("Push", "ArrowUpload", TomDeCor.Destaque, "git.push"),
        new("Cherry-pick", "ArrowSplit", TomDeCor.Roxo, "git.cherry-pick"),
        new("Stash", "Box", TomDeCor.Amarelo, null, ["git.stash", "git.stash-apply", "git.stash-pop"]),
        new("Branch", "BranchFork", TomDeCor.Roxo, null, ["projeto.branches", "git.branch-criar", "git.branch-renomear", "git.branch-excluir", "git.limpeza", "git.worktree-lote", "git.worktree-remover-lote", "git.rebase", "git.merge", "git.revert"]),
        new("Comparar", "ArrowSwap", TomDeCor.Roxo, "projeto.comparar-branches", Dica: Textos.Ler("BranchesCompararAtual")),
        new("Mais", "MoreHorizontal", TomDeCor.Neutro, null, ["git.status", "git.historico-marcados", ComandosDoProjetoModulo.IdDoDiffDosMarcados, "git.cherry-fila", "janela.marcar-todos", "janela.limpar-selecao", "git.desfazer-commit", "git.buscar-commit", "mais.diagnostico", "mais.ferramentas"]),
    ];

    readonly ICatalogoDeComandos _catalogo;
    readonly CoordenadorDeOperacoes _coordenador;
    readonly IProjetos _projetos;

    public BarraDeAcoesViewModel(
        ICatalogoDeComandos catalogo, CoordenadorDeOperacoes coordenador, IProjetos projetos)
    {
        (_catalogo, _coordenador, _projetos) = (catalogo, coordenador, projetos);
        Acoes = [.. Definicoes.Select(d => new AcaoDaBarra(d))];
        Atualizar();
        _coordenador.Alterado += Atualizar;
        _projetos.Alterado += AoAlterarProjetos;
    }

    public IReadOnlyList<AcaoDaBarra> Acoes { get; }

    public void Dispose()
    {
        _coordenador.Alterado -= Atualizar;
        _projetos.Alterado -= AoAlterarProjetos;
    }

    /// <summary>Releitura dos motivos: muda com a operação em curso e a seleção.</summary>
    public void Atualizar()
    {
        foreach (var acao in Acoes) Preencher(acao);
    }

    /// <summary>Por que o comando não pode rodar agora (nulo se pode).</summary>
    public string? Motivo(IComando comando)
    {

        if (comando.PodeExecutar()) return null;
        if (ComandosDaJanelaModulo.EmBreve.Contains(comando.Id)) return Textos.Ler("ComandoEmBreve");
        return Textos.Ler(_coordenador.EmAndamento ? "ComandoAguardeAOperacaoTerminar" : "BarraMarqueUmProjeto");
    }

    void AoAlterarProjetos(object? origem, EventArgs e) => Atualizar();

    void Preencher(AcaoDaBarra acao)
    {
        var definicao = acao.Definicao;
        if (definicao.IdsDoMenu is { } ids)
        {
            var itens = ids.Select(_catalogo.Obter).OfType<IComando>().Select(c => new ItemDeMenu(c, Motivo(c))).ToList();
            acao.Menu = itens;
            acao.Principal = null;
            acao.Motivo = itens.Count == 0 ? Textos.Ler("ComandoEmBreve") : itens.TrueForAll(i => !i.Habilitado) ? itens[0].Motivo : null;
            return;
        }

        var comando = definicao.IdPrincipal is null ? null : _catalogo.Obter(definicao.IdPrincipal);
        acao.Principal = comando;
        acao.Motivo = comando is null ? Textos.Ler("ComandoEmBreve") : Motivo(comando);
    }
}
