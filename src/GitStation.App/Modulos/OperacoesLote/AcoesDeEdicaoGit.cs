using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.Remotos;
using GitStation.Core.Operacoes.Revert;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.OperacoesLote;

public sealed class AcoesDeEdicaoGit(AcoesGit acoes, IProjetos projetos, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas,
    IServicoDeDialogos dialogos, AmendEmProjeto amend, GerenciarRemotosEmProjeto remotos, RevertEmProjeto revert,
    GitStation.Core.Operacoes.Patch.AplicarPatch aplicarPatch)
{
    /// <summary>A janela monta a prévia e devolve o que aplicar; a aplicação passa pelo coordenador (Atividade, conflito).</summary>
    public Task AplicarPatchAsync() => ComProjeto(Textos.Ler("ComandoAplicarPatch"), async projeto =>
    {
        if (await janelas.AbrirDialogoAsync(Patch.JanelaAplicarPatch.Id, projeto) is GitStation.Core.Operacoes.Patch.OpcoesDeAplicarPatch opcoes)
            await acoes.Rodar(aplicarPatch, opcoes);
    });

    public Task AmendAsync() => ComProjeto(Textos.Ler("Amend"), async projeto =>
    {
        var titulo = Textos.Ler("Amend");
        var previa = await amend.PrepararAsync(projeto);
        if (!previa.EhOk)
        {
            await dialogos.InformarAsync(titulo, previa.Erro.ToString());
            return;
        }

        var aviso = Textos.Ler(previa.Valor.Remotas.Count > 0 ? "AmendPublicado" : "AmendLocal");
        var resposta = await Perguntar(new(titulo, Textos.Formatar("AmendContexto", projeto.Nome, previa.Valor.Branch),
            [new CampoInformacao("publicacao", Textos.Ler("Publicacao"), [aviso, .. previa.Valor.Remotas]),
                new CampoInformacao("arquivos", "Staging", previa.Valor.ArquivosEmStaging is { Count: > 0 } arquivos
                    ? arquivos : [Textos.Ler("SemStagingAmend")]),
                new CampoTexto("mensagem", Textos.Ler("MensagemCommit"), previa.Valor.Mensagem, VariasLinhas: true, Obrigatorio: true)],
            Textos.Ler("VerPrevia")));
        if (resposta is not null) await acoes.Rodar(amend, new OpcoesDeAmend(previa.Valor, resposta.Texto("mensagem")));
    });

    public Task RevertAsync() => ComProjeto(Textos.Ler("ReverterCommit"), async projeto =>
    {
        var titulo = Textos.Ler("ReverterCommit");
        var resposta = await Perguntar(new(titulo, Textos.Formatar("ReverterContexto", projeto.Nome),
            [new CampoTexto("commit", Textos.Ler("HashOuRef"), Obrigatorio: true)], Textos.Ler("ConsultarCommit")));
        if (resposta is null) return;
        var preparado = await revert.PrepararAsync(projeto, resposta.Texto("commit").Trim());
        if (!preparado.EhOk)
        {
            await dialogos.InformarAsync(titulo, preparado.Erro.ToString());
            return;
        }

        var plano = preparado.Valor;
        if (plano.Pais.Count > 0)
        {
            var escolhas = plano.Pais.Select(p => Textos.Formatar("PaiMerge", p.Numero, p.Sha[..12], p.Assunto)).ToArray();
            var escolhaInicial = Textos.Ler("SelecionePai");
            resposta = await Perguntar(new(Textos.Ler("ReverterMerge"), Textos.Ler("ReverterMergeDica"),
                [new CampoOpcoes("pai", Textos.Ler("PreservarPai"), [escolhaInicial, .. escolhas])], Textos.Ler("VerPrevia")));
            if (resposta is null) return;
            var indice = Array.IndexOf(escolhas, resposta.Texto("pai"));
            if (indice < 0)
            {
                await dialogos.InformarAsync(titulo, Textos.Ler("ReverterExigePai"));
                return;
            }
            plano = plano with { Pai = plano.Pais[indice].Numero };
        }
        await acoes.Rodar(revert, plano);
    });

    public Task RemotosAsync() => ComProjeto(Textos.Ler("GerenciarRemotos"), EditarRemotosAsync);

    public Task RemotosAsync(string caminho) => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
        var projeto = projetos.Todos.FirstOrDefault(p => StringComparer.OrdinalIgnoreCase.Equals(p.Caminho, caminho));
        if (projeto is not null) await EditarRemotosAsync(projeto);
        else await dialogos.InformarAsync(Textos.Ler("GerenciarRemotos"), Textos.Ler("AtividadeProjetoRemovido"));
    });

    async Task EditarRemotosAsync(Projeto projeto)
    {
        var titulo = Textos.Ler("GerenciarRemotos");
        var lidos = await remotos.ListarAsync(projeto);
        if (!lidos.EhOk)
        {
            await dialogos.InformarAsync(titulo, lidos.Erro.ToString());
            return;
        }
        var opcoes = new Dictionary<string, AcaoDeRemoto> { [Textos.Ler("AdicionarRemoto")] = AcaoDeRemoto.Adicionar };
        if (lidos.Valor.Count > 0)
        {
            opcoes.Add(Textos.Ler("RenomearRemoto"), AcaoDeRemoto.Renomear);
            opcoes.Add(Textos.Ler("AlterarEnderecoFetch"), AcaoDeRemoto.AlterarUrl);
        }
        var escolha = await Perguntar(new(titulo, projeto.Nome,
            [new CampoInformacao("atual", Textos.Ler("Remotos"), lidos.Valor.Count == 0
                ? [Textos.Ler("NenhumRemoto")] : [.. lidos.Valor.Select(r => r.Descricao)]),
                new CampoOpcoes("acao", Textos.Ler("Acao"), [.. opcoes.Keys])], Textos.Ler("Continuar")));
        if (escolha is null) return;
        var escolhida = escolha.Texto("acao");
        if (!opcoes.TryGetValue(escolhida, out var acao)) return;
        CampoDeFormulario nome = acao == AcaoDeRemoto.Adicionar
            ? new CampoTexto("nome", Textos.Ler("NomeRemoto"), Obrigatorio: true)
            : new CampoOpcoes("nome", Textos.Ler("Remoto"), [.. lidos.Valor.Select(r => r.Nome)]);
        var valor = Textos.Ler(acao == AcaoDeRemoto.Renomear ? "NovoNome" : "EnderecoRemoto");
        var resposta = await Perguntar(new(escolhida, projeto.Nome,
            [nome, new CampoTexto("valor", valor, Obrigatorio: true)], Textos.Ler("VerPrevia")));
        if (resposta is null) return;
        var selecionado = resposta.Texto("nome").Trim();
        await acoes.Rodar(remotos, new PlanoDeRemoto(projeto, acao, selecionado, resposta.Texto("valor").Trim(),
            lidos.Valor.FirstOrDefault(r => r.Nome == selecionado)));
    }

    Task ComProjeto(string titulo, Func<Projeto, Task> executar) => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
        if (projetos.Marcados.Count == 1) await executar(projetos.Marcados[0]);
        else await dialogos.InformarAsync(titulo, Textos.Ler("SelecioneProjeto"));
    });

    async Task<RespostaDeFormulario?> Perguntar(PedidoDeFormulario pedido) =>
        await janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) as RespostaDeFormulario;
}
