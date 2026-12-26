using GitStation.App.Localizacao;
using GitStation.Core.CherryPick;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.CherryPick;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Ações sobre os commits marcados: aplicar agora, guardar em stash e entrar na fila.</summary>
public sealed partial class JanelaCherryPickViewModel
{
    public async Task AplicarAgoraAsync()
    {
        var destino = Destino.Trim();
        var planos = await MontarPlanosAsync(destino);
        if (planos.Count == 0) return;
        ResultadoDireto = "";
        var resultado = await _coordenador.ExecutarAsync(_cherry, new OpcoesDeCherryPick(planos, destino));
        ResultadoDireto = DescreverResultadoDireto(resultado);
        if (resultado is not { EhOk: true })
        {
            AvisarSemResumo("Cherry-pick", resultado);
            return;
        }

        var caminhos = resultado.Valor.Itens.Select(item => item.Projeto.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await CarregarCherryPickAsync(Paineis.Where(p => caminhos.Contains(p.Projeto.Caminho)), atualizarBranches: true);
        TotalMarcados = Paineis.Sum(p => p.QuantidadeMarcados);
    }

    internal static string DescreverResultadoDireto(Core.Resultado<ResumoDoLote<ResultadoDeCherryPick>>? resultado)
    {
        if (resultado is null) return Textos.Ler("FilaOutraOperacao");
        if (!resultado.EhOk)
            return resultado.Erro == Core.Erro.Cancelado ? Textos.Ler("CherryCancelado") : resultado.Erro.ToString();

        var resumo = resultado.Valor;
        var aplicados = resumo.Itens.Sum(i => i.Resultado.Dados?.Aplicados ?? 0);
        var pulados = resumo.Itens.Sum(i => i.Resultado.Dados?.Pulados ?? 0);
        var naoExecutados = resumo.Itens.Sum(i => i.Resultado.Dados?.NaoExecutados ?? 0);
        var texto = Core.Plural.De(aplicados, "CommitsAplicados");
        if (pulados > 0) texto += $" · {Core.Plural.De(pulados, "Pulados")}";
        if (naoExecutados > 0) texto += $" · {Core.Plural.De(naoExecutados, "NaoExecutados")}";
        if (resumo.Erros > 0 || resumo.Avisos > 0 || resumo.Interrompido)
            texto += " · " + Textos.Formatar("VejaDetalhesNaSaida", Core.Saida.FormatadorDeResumo.Totais(resumo));
        return texto;
    }

    public async Task GuardarEmStashAsync()
    {
        var planos = await MontarPlanosAsync(Destino);
        if (planos.Count == 0) return;
        ResultadoDireto = "";
        var resultado = await _coordenador.ExecutarAsync(_stash, new OpcoesDeStashDeCommits(planos));
        ResultadoDireto = DescreverResultadoDoStash(resultado);
        if (resultado is not { EhOk: true }) AvisarSemResumo(Textos.Ler("CherryStashDeCommits"), resultado);
    }

    internal static string DescreverResultadoDoStash(Core.Resultado<ResumoDoLote<ResultadoDeStashDeCommits>>? resultado)
    {
        if (resultado is null) return Textos.Ler("FilaOutraOperacao");
        if (!resultado.EhOk)
            return resultado.Erro == Core.Erro.Cancelado ? Textos.Ler("CherryStashCancelado") : resultado.Erro.ToString();

        var resumo = resultado.Valor;
        var criados = resumo.Itens.Sum(i => i.Resultado.Dados?.Criados ?? 0);
        var texto = Core.Plural.De(criados, "StashesCriados");
        if (resumo.Erros > 0 || resumo.Avisos > 0 || resumo.Interrompido)
            texto += " · " + Textos.Formatar("VejaDetalhesNaSaida", Core.Saida.FormatadorDeResumo.Totais(resumo));
        return texto;
    }

    public async Task AdicionarAFilaAsync()
    {
        var novos = new List<ItemDaFila>();
        foreach (var painel in Paineis)
        {
            var marcados = painel.Marcados;
            if (marcados.Count == 0) continue;
            var origens = await _leitor.OndeEstaoAsync(painel.Projeto.Caminho, marcados.Select(c => c.Hash), painel.Mapa);
            novos.AddRange(marcados.Select(commit => LeitorDeDetalhes.ParaItem(painel.Projeto, commit, origens[commit.Hash])));
        }

        if (novos.Count == 0) return;
        var entrou = _fila.Adicionar(novos);
        if (entrou < 0) Aviso?.Invoke(Textos.Ler("InterfaceFilaDeCherryPick"), Textos.Ler("CherryFilaRodando"), Situacao.Aviso);
        else
        {
            foreach (var painel in Paineis) painel.DesmarcarTudo();
            Aviso?.Invoke(Textos.Ler("InterfaceFilaDeCherryPick"), entrou == novos.Count ? Textos.Formatar("CherryNaFila", Core.Plural.De(entrou, "Commits")) : Textos.Formatar("CherryNaFilaJaEstavam", Core.Plural.De(entrou, "Commits"), novos.Count - entrou), Situacao.Ok);
        }
    }

    async Task<IReadOnlyList<PlanoDeCherryPick>> MontarPlanosAsync(string destino)
    {
        var planos = new List<PlanoDeCherryPick>();
        foreach (var painel in Paineis.Where(p => p.QuantidadeMarcados > 0))
            planos.Add(await _preparador.DeCommitsAsync(painel.Projeto, painel.Marcados, destino, painel.Mapa));
        return planos;
    }

    void AvisarSemResumo<T>(string titulo, Core.Resultado<ResumoDoLote<T>>? resultado)
    {
        var situacao = resultado is { EhOk: false } falha && falha.Erro != Core.Erro.Cancelado ? Situacao.Erro : Situacao.Aviso;
        Aviso?.Invoke(titulo, ResultadoDireto, situacao);
    }
}
