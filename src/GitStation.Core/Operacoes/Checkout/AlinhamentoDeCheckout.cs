using System.Xml;
using System.Xml.Linq;
using GitStation.Core.Configuracoes;
using GitStation.Core.Operacoes.Tags;

namespace GitStation.Core.Operacoes.Checkout;

public sealed class AlinhamentoDeCheckout(
    ServicoDeConfiguracoes configuracoes, IProjetos projetos, IGit git, ConsultasGit consultas, IServicoDeDialogos dialogos)
{
    readonly TagsDoOrigin _tags = new(git);

    /// <summary>
    /// Roda cada regra cujas origens estão entre os projetos trocados, uma de cada vez, no destino de cada regra.
    /// </summary>
    public async Task<ConclusaoDoLote<ResultadoDeCheckout>> AplicarAsync(
        IReadOnlyList<ItemDoLote<ResultadoDeCheckout>> itens, bool interrompido, CancellationToken cancelar)
    {
        var regra = configuracoes.Atual.RegraDeCheckout;
        if (!regra.Ligada || interrompido || cancelar.IsCancellationRequested) return new();
        var disparadas = regra.Todos.Where(a => itens.Any(i => a.TemOrigem(i.Projeto.Nome))).ToArray();
        if (disparadas.Length == 0) return new();
        if (regra.Validar() is { } erro) return Aviso(erro.ToString());

        var (resultados, observacoes) = (new List<ItemDoLote<ResultadoDeCheckout>>(), new List<ObservacaoDoLote>());
        foreach (var alinhamento in disparadas)
        {
            var conclusao = await AlinharAsync(alinhamento, itens, disparadas.Length > 1, cancelar);
            resultados.AddRange(conclusao.Itens);
            observacoes.AddRange(conclusao.Observacoes);
        }
        return new() { Itens = resultados, Observacoes = observacoes };
    }

    async Task<ConclusaoDoLote<ResultadoDeCheckout>> AlinharAsync(
        AlinhamentoDeGrupo regra, IReadOnlyList<ItemDoLote<ResultadoDeCheckout>> itens, bool varias, CancellationToken cancelar)
    {
        var prefixo = varias ? $"{regra.Rotulo}: " : "";
        var conclusao = await AlinharUmaAsync(regra, [.. itens.Where(i => regra.TemOrigem(i.Projeto.Nome))], cancelar);
        return prefixo.Length == 0 ? conclusao
            : conclusao with { Observacoes = [.. conclusao.Observacoes.Select(o => o with { Texto = prefixo + o.Texto })] };
    }

    async Task<ConclusaoDoLote<ResultadoDeCheckout>> AlinharUmaAsync(
        AlinhamentoDeGrupo regra, IReadOnlyList<ItemDoLote<ResultadoDeCheckout>> origens, CancellationToken cancelar)
    {
        var versoes = new List<(string Nome, string Versao)>();
        foreach (var item in origens)
        {
            var projeto = item.Projeto;
            if (item.Resultado.Dados?.Trocou != true)
                return Aviso(Mensagens.Formatar("AlinhamentoIncompleto", projeto.Nome));
            var caminho = regra.ArquivoXml.Replace('\\', '/');
            var xml = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("show").Argumento($"HEAD:{caminho}"), cancelar);
            var versao = xml.EhOk ? LerPropriedade(xml.Valor.Saida, regra.Propriedade) : null;
            if (versao is null)
                return Aviso(Mensagens.Formatar("AlinhamentoNaoLeu", projeto.Nome, regra.Propriedade, caminho));
            versoes.Add((projeto.Nome, versao));
        }

        if (versoes.Select(v => v.Versao).Distinct(StringComparer.Ordinal).Count() != 1)
            return Aviso(Mensagens.Formatar("AlinhamentoDivergentes", string.Join(", ", versoes.Select(v => $"{v.Nome}: {v.Versao}"))));

        var tag = "refs/tags/" + versoes[0].Versao;
        var destinoIndividual = !string.IsNullOrWhiteSpace(regra.ProjetoDestino);
        var destinos = projetos.Todos.Where(p => !regra.TemOrigem(p.Nome) && (destinoIndividual
            ? p.Caminho.Equals(regra.ProjetoDestino, StringComparison.OrdinalIgnoreCase)
            : p.Grupos.Contains(regra.GrupoDestino, StringComparer.OrdinalIgnoreCase))).ToArray();
        if (destinos.Length == 0) return Aviso(destinoIndividual
            ? Mensagens.Formatar("AlinhamentoDestinoIndisponivel", regra.ProjetoDestino)
            : Mensagens.Ler("AlinhamentoGrupoVazio"));

        var plano = new List<(Projeto Projeto, string Commit)>();
        var impedimentos = new List<string>();
        foreach (var destino in destinos)
        {
            var commit = await CommitDaTagAsync(destino, tag, cancelar);
            if (commit.Length == 0) impedimentos.Add(Mensagens.Formatar("AlinhamentoTagIndisponivel", destino.Nome, versoes[0].Versao));
            else if (await ImpedimentoAsync(destino, cancelar) is { } motivo) impedimentos.Add($"{destino.Nome}: {motivo}");
            else if (await _tags.DecidirAsync(destino.Caminho, destino.Nome, versoes[0].Versao, dialogos, cancelar) is { Erro: { } erroDaTag })
                impedimentos.Add($"{destino.Nome}: {erroDaTag.Causa}");
            else plano.Add((destino, await CommitDaTagAsync(destino, tag, cancelar)));
        }

        if (impedimentos.Count > 0) return new() { Observacoes = [.. impedimentos.Select(m => new ObservacaoDoLote(m, Situacao.Aviso))] };

        var previa = new Previa(regra.Nome.Trim().Length > 0 ? Mensagens.Formatar("AlinhamentoTituloRegra", regra.Nome.Trim()) : Mensagens.Ler("AlinhamentoTitulo"),
            Mensagens.Formatar("AlinhamentoPergunta", versoes[0].Versao),
            [.. versoes.Select(v => Mensagens.Formatar("AlinhamentoIndica", v.Nome, v.Versao)), .. destinos.Select(p => Mensagens.Formatar("AlinhamentoDestino", p.Nome))]);
        if (!await dialogos.ConfirmarAsync(previa)) return Aviso(Mensagens.Ler("AlinhamentoCancelado"));

        var resultados = new List<ItemDoLote<ResultadoDeCheckout>>();
        foreach (var (destino, commit) in plano)
        {
            cancelar.ThrowIfCancellationRequested();
            var erroAtual = await ImpedimentoAsync(destino, cancelar);
            if (erroAtual is not null)
            {
                resultados.Add(new(destino, ResultadoDoProjeto<ResultadoDeCheckout>.Falha(erroAtual)));
                break;
            }

            var troca = await git.ExecutarAsync(Git.Em(destino.Caminho).Comando("checkout")
                .Opcao("--detach").Opcao("--no-overwrite-ignore").Argumento(commit), cancelar);
            resultados.Add(new(destino, troca.EhOk
                ? ResultadoDoProjeto<ResultadoDeCheckout>.Aviso(Mensagens.Formatar("AlinhamentoAlinhado", versoes[0].Versao), new(true, TipoDeRef.Tag))
                : ResultadoDoProjeto<ResultadoDeCheckout>.Falha(troca.Erro)));
            if (!troca.EhOk) break;
        }
        return new() { Itens = resultados };
    }

    // Lido de novo depois da pergunta da tag divergente: se o usuário escolheu a do origin, o commit mudou.
    async Task<string> CommitDaTagAsync(Projeto destino, string tag, CancellationToken cancelar)
    {
        var commit = await git.ExecutarBrutoAsync(Git.Em(destino.Caminho).Comando("rev-parse")
            .Opcao("--verify").Opcao("--end-of-options").Argumento(tag + "^{commit}"), cancelar);
        return commit.Sucesso ? commit.PrimeiraLinha().Trim() : "";
    }

    async Task<string?> ImpedimentoAsync(Projeto projeto, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento) return andamento;
        var status = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain"), cancelar);
        return status.EhOk
            ? status.Valor.Texto.Length > 0 ? Mensagens.Ler("HaAlteracoesLocais") : null
            : status.Erro.ToString();
    }

    internal static string? LerPropriedade(byte[] xml, string caminho)
    {
        try
        {
            using var texto = new MemoryStream(xml, writable: false);
            using var leitor = XmlReader.Create(texto, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var atual = XDocument.Load(leitor).Root;
            foreach (var nome in caminho.Split('/'))
                atual = atual?.Elements().FirstOrDefault(e => e.Name.LocalName == nome);
            return atual?.Value.Trim() is { Length: > 0 } valor ? valor : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    static ConclusaoDoLote<ResultadoDeCheckout> Aviso(string mensagem) =>
        new() { Observacoes = [new(mensagem, Situacao.Aviso)] };
}
