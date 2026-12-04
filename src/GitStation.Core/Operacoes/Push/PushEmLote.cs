using GitStation.Core.Estado;
using GitStation.Core.Operacoes.Decoradores;

namespace GitStation.Core.Operacoes.Push;

public sealed record OpcoesDePush(bool Forcar = false, bool PublicarNova = false, IReadOnlyList<PreviaDePush>? Previa = null);

public sealed record ResultadoDePush(int Enviados, bool Publicada);

public sealed record PreviaDePush(Projeto Projeto, string Branch, bool TemUpstream, int Ahead, int Behind, bool Ignorado, string Aviso)
{
    internal PlanoDePush? Plano { get; init; }

    public string Destino => Plano?.Descricao ?? "";
}

/// <summary>Push em lote para o origin, com a revisão local e o destino fixados pela prévia.</summary>
public sealed class PushEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, LeitorDeEstado estados, IRegrasDeProtecao regras, EnvioParaOrigin envio)
    : OperacaoEmLote<OpcoesDePush, ResultadoDePush>(projetos, dialogos, progresso)
{
    public override string Id => "git.push";

    public override string Nome => "Push";

    /// <summary>Projetos em paralelo: cada prévia consulta o servidor (ls-remote), e em fila o tempo somava.</summary>
    public Task<IReadOnlyList<PreviaDePush>> ListarAsync(IEnumerable<Projeto> alvo, CancellationToken cancelar = default) =>
        EmParalelo.MapearAsync(alvo, AvaliarAsync, cancelar);

    protected override async Task<OpcoesDePush> PrepararOpcoesAsync(OpcoesDePush opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        opcoes.Previa is null ? opcoes with { Previa = await ListarAsync(alvo, cancelar) } : opcoes;

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDePush opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(opcoes.Forcar
            ? new Previa("Push forçado", "O histórico da referência exibida pode ser reescrito. Se ela mudar, o push será recusado.",
                [.. opcoes.Previa!.Select(p => $"{p.Projeto.Nome}: {(p.Ignorado ? p.Aviso : p.Destino)}")])
            : null);

    protected override async Task<ResultadoDoProjeto<ResultadoDePush>> ExecutarEmProjeto(Projeto projeto, OpcoesDePush opcoes, CancellationToken cancelar)
    {
        var previa = opcoes.Previa!.FirstOrDefault(p => string.Equals(p.Projeto.Caminho, projeto.Caminho, StringComparison.OrdinalIgnoreCase));
        if (previa is null) return ResultadoDoProjeto<ResultadoDePush>.Aviso("projeto ausente da prévia");
        if (previa.Plano is not { } plano) return ResultadoDoProjeto<ResultadoDePush>.Aviso($"ignorado - {previa.Aviso}");
        if (plano.Nova && !opcoes.PublicarNova)
            return ResultadoDoProjeto<ResultadoDePush>.Aviso($"{previa.Branch} - marque a opção para publicar a branch nova");
        var estado = await estados.LerAsync(projeto, cancelar);
        if (estado.Operacao.Length > 0) return ResultadoDoProjeto<ResultadoDePush>.Aviso($"ignorado - {estado.Operacao}");
        if (estado.Falha.Length > 0) return ResultadoDoProjeto<ResultadoDePush>.Falha(estado.Falha);
        if (!plano.Nova && !plano.DefinirUpstream && previa.Ahead == 0 && previa.Behind == 0) return ResultadoDoProjeto<ResultadoDePush>.Aviso($"{previa.Branch} - nada para enviar");

        var enviado = await envio.EnviarAsync(projeto.Caminho, plano, opcoes.Forcar, opcoes.PublicarNova, [], cancelar);
        if (!enviado.EhOk) return ResultadoDoProjeto<ResultadoDePush>.Falha($"{previa.Branch} - {enviado.Erro.Causa}", enviado.Erro.Explicacao, enviado.Erro.AcaoSugerida);

        var texto = plano.Nova ? enviado.Valor : $"{plano.Destino} - {Plural.De(previa.Ahead, "commit")} enviado(s)";
        return ResultadoDoProjeto<ResultadoDePush>.Ok(new(previa.Ahead, plano.Nova), texto);
    }

    async Task<PreviaDePush> AvaliarAsync(Projeto projeto, CancellationToken cancelar)
    {
        var e = await estados.LerAsync(projeto, cancelar);
        var previa = new PreviaDePush(projeto, e.Branch, e.TemUpstream, 0, 0, true, "");
        if (e.Falha.Length > 0) return previa with { Aviso = e.Falha };
        if (e.Operacao.Length > 0) return previa with { Aviso = $"{e.Operacao} - conclua ou aborte antes" };
        if (e.Detached) return previa with { Aviso = "detached HEAD - faça checkout de uma branch" };
        if (regras.ProtegidaParaPush(e.Branch)) return previa with { Aviso = "BLOQUEADO: branch protegida (Configurações > Proteção de branches)" };

        var resultado = await envio.PrepararAsync(projeto.Caminho, e.Branch, "origin", usarUpstream: true, cancelar);
        if (!resultado.EhOk) return previa with { Aviso = resultado.Erro.Causa };
        var plano = resultado.Valor;
        var aviso = plano.Nova ? "marque a opção para publicar" : plano.Behind > 0 ? $"o origin tem {Plural.De(plano.Behind, "commit")} que você não tem"
            : plano.Ahead == 0 && !plano.DefinirUpstream ? "nada para enviar" : "";
        return previa with { Ahead = plano.Ahead, Behind = plano.Behind, Ignorado = false, Aviso = aviso, Plano = plano };
    }
}
