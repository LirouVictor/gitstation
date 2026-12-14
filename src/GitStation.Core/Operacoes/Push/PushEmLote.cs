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

    public override int Paralelismo => EmParalelo.LimiteDeRede;

    /// <summary>O destino fixado na prévia; sem plano, o projeto nem contata o servidor.</summary>
    protected override Task<IReadOnlyList<string>> ServidoresAsync(Projeto projeto, OpcoesDePush opcoes, CancellationToken cancelar) =>
        Task.FromResult<IReadOnlyList<string>>(
            Previa(opcoes, projeto)?.Plano is { } plano && ServidoresDoProjeto.Host(plano.Url) is { Length: > 0 } host ? [host] : []);

    /// <summary>
    /// Projetos em paralelo: cada prévia consulta o servidor (ls-remote), e em fila o tempo somava. Como no lote, o
    /// primeiro de cada servidor consulta sozinho, para nunca abrir dois pedidos de credencial juntos.
    /// </summary>
    public async Task<IReadOnlyList<PreviaDePush>> ListarAsync(IEnumerable<Projeto> alvo, CancellationToken cancelar = default)
    {
        using var portao = new PortaoDeCredenciais();
        return await EmParalelo.MapearAsync(alvo, (p, c) => AvaliarNaVezAsync(p, portao, c), cancelar);
    }

    async Task<PreviaDePush> AvaliarNaVezAsync(Projeto projeto, PortaoDeCredenciais portao, CancellationToken cancelar)
    {
        using var vez = await portao.EntrarAsync(await envio.ServidoresAsync(projeto.Caminho, cancelar), cancelar);
        var previa = await AvaliarAsync(projeto, cancelar);
        vez.Concluir(previa.Plano is not null);
        return previa;
    }

    protected override async Task<OpcoesDePush> PrepararOpcoesAsync(OpcoesDePush opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        opcoes.Previa is null ? opcoes with { Previa = await ListarAsync(alvo, cancelar) } : opcoes;

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDePush opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(opcoes.Forcar
            ? new Previa(Mensagens.Ler("PushForcado"), Mensagens.Ler("PushReescrito"),
                [.. opcoes.Previa!.Select(p => $"{p.Projeto.Nome}: {(p.Ignorado ? p.Aviso : p.Destino)}")])
            : null);

    protected override async Task<ResultadoDoProjeto<ResultadoDePush>> ExecutarEmProjeto(Projeto projeto, OpcoesDePush opcoes, CancellationToken cancelar)
    {
        var previa = Previa(opcoes, projeto);
        if (previa is null) return ResultadoDoProjeto<ResultadoDePush>.Aviso(Mensagens.Ler("PushAusenteDaPrevia"));
        if (previa.Plano is not { } plano) return ResultadoDoProjeto<ResultadoDePush>.Aviso(Mensagens.Formatar("PushIgnorado", previa.Aviso));
        if (plano.Nova && !opcoes.PublicarNova)
            return ResultadoDoProjeto<ResultadoDePush>.Aviso(Mensagens.Formatar("PushMarqueNova", previa.Branch));
        var estado = await estados.LerAsync(projeto, cancelar);
        if (estado.Operacao.Length > 0) return ResultadoDoProjeto<ResultadoDePush>.Aviso(Mensagens.Formatar("PushIgnorado", estado.Operacao));
        if (estado.Falha.Length > 0) return ResultadoDoProjeto<ResultadoDePush>.Falha(estado.Falha);
        if (!plano.Nova && !plano.DefinirUpstream && previa.Ahead == 0 && previa.Behind == 0) return ResultadoDoProjeto<ResultadoDePush>.Aviso(Mensagens.Formatar("PushNadaParaEnviar", previa.Branch));

        var enviado = await envio.EnviarAsync(projeto.Caminho, plano, opcoes.Forcar, opcoes.PublicarNova, [], cancelar);
        if (!enviado.EhOk) return ResultadoDoProjeto<ResultadoDePush>.Falha(Mensagens.Formatar("PushErro", previa.Branch, enviado.Erro.Causa), enviado.Erro.Explicacao, enviado.Erro.AcaoSugerida);

        var texto = plano.Nova ? enviado.Valor : $"{plano.Destino} - {Plural.De(previa.Ahead, "CommitsEnviados")}";
        return ResultadoDoProjeto<ResultadoDePush>.Ok(new(previa.Ahead, plano.Nova), texto);
    }

    static PreviaDePush? Previa(OpcoesDePush opcoes, Projeto projeto) =>
        opcoes.Previa!.FirstOrDefault(p => string.Equals(p.Projeto.Caminho, projeto.Caminho, StringComparison.OrdinalIgnoreCase));

    async Task<PreviaDePush> AvaliarAsync(Projeto projeto, CancellationToken cancelar)
    {
        var e = await estados.LerAsync(projeto, cancelar);
        var previa = new PreviaDePush(projeto, e.Branch, e.TemUpstream, 0, 0, true, "");
        if (e.Falha.Length > 0) return previa with { Aviso = e.Falha };
        if (e.Operacao.Length > 0) return previa with { Aviso = Mensagens.Formatar("PushConcluaOuAborte", e.Operacao) };
        if (e.Detached) return previa with { Aviso = Mensagens.Ler("PushDetached") };
        if (regras.ProtegidaParaPush(e.Branch)) return previa with { Aviso = Mensagens.Ler("PushBloqueioProtegida") };

        var resultado = await envio.PrepararAsync(projeto.Caminho, e.Branch, "origin", usarUpstream: true, cancelar);
        if (!resultado.EhOk) return previa with { Aviso = resultado.Erro.Causa };
        var plano = resultado.Valor;
        var aviso = plano.Nova ? Mensagens.Ler("PushMarqueParaPublicar") : plano.Behind > 0 ? Mensagens.Formatar("PushOriginTem", Plural.De(plano.Behind, "Commits"))
            : plano.Ahead == 0 && !plano.DefinirUpstream ? Mensagens.Ler("PushNada") : "";
        return previa with { Ahead = plano.Ahead, Behind = plano.Behind, Ignorado = false, Aviso = aviso, Plano = plano };
    }
}
