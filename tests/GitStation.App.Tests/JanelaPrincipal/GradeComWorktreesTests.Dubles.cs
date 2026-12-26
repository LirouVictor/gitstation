using GitStation.Core;
using GitStation.Core.Estado;
using GitStation.Core.Projetos;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>Configuração e leitor de mentira que contam as leituras e controlam a descoberta.</summary>
public sealed partial class GradeComWorktreesTests
{
    /// <summary>Configuração real, contando as releituras do registro de worktrees.</summary>
    sealed class ReleituraContada(ConfiguracaoDeProjetos real) : IConfiguracaoDeProjetos
    {
        public int Releituras { get; private set; }

        public void ReleWorktrees()
        {
            Releituras++;
            real.ReleWorktrees();
        }

        public Task ReleWorktreesAsync(CancellationToken cancelar = default)
        {
            Releituras++;
            return real.ReleWorktreesAsync(cancelar);
        }

        public CatalogoDeProjetos Catalogo => real.Catalogo;
        public IReadOnlyList<Projeto> Projetos => real.Projetos;
        public IReadOnlyList<Projeto> Worktrees => real.Worktrees;
        public string Aviso => real.Aviso;
        public bool Ligado => real.Ligado;
        public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo) => real.Salvar(catalogo);
        public Resultado<Nada> SalvarModoBeta(bool ligado) => real.SalvarModoBeta(ligado);
        public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados) =>
            real.SalvarRaiz(raiz, encontrados, mostrados);

        public event EventHandler? Alterado
        {
            add => real.Alterado += value;
            remove => real.Alterado -= value;
        }
    }

    /// <summary>Descoberta que só termina quando o teste manda, seguindo o contrato de <see cref="IConfiguracaoDeProjetos.ReleWorktreesAsync"/>.</summary>
    sealed class DescobertaControlada(IReadOnlyList<Projeto> projetos) : IConfiguracaoDeProjetos
    {
        TaskCompletionSource<IReadOnlyList<Projeto>?>? _pendente;

        public int Releituras { get; private set; }
        public List<CancellationToken> Cancelamentos { get; } = [];
        public CatalogoDeProjetos Catalogo { get; } = new();
        public IReadOnlyList<Projeto> Projetos { get; private set; } = projetos;
        public IReadOnlyList<Projeto> Worktrees { get; private set; } = [];
        public string Aviso => "";
        public bool Ligado => false;
        public event EventHandler? Alterado;

        public async Task ReleWorktreesAsync(CancellationToken cancelar = default)
        {
            Releituras++;
            Cancelamentos.Add(cancelar);
            _pendente = new();
            var lidas = await _pendente.Task;
            cancelar.ThrowIfCancellationRequested();
            if (lidas is null) return;
            Worktrees = lidas;
            Alterado?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Termina a descoberta; nulo é "nada mudou".</summary>
        public void Concluir(IReadOnlyList<Projeto>? worktrees) => _pendente!.SetResult(worktrees);

        public void Trocar(IReadOnlyList<Projeto> novos)
        {
            Projetos = novos;
            Alterado?.Invoke(this, EventArgs.Empty);
        }

        public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo) => Resultado.Ok();
        public Resultado<Nada> SalvarModoBeta(bool ligado) => Resultado.Ok();
        public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados) => Resultado.Ok();
    }

    sealed class LeitorContado : ILeitorDeSituacao
    {
        public int Leituras { get; private set; }

        public List<IReadOnlyList<Projeto>> Lidos { get; } = [];

        public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
        {
            Leituras++;
            Lidos.Add(projetos);
            return Task.FromResult<IReadOnlyList<SituacaoDoProjeto>>([.. projetos.Select(p => new SituacaoDoProjeto(new EstadoDoProjeto(p), ""))]);
        }
    }
}
