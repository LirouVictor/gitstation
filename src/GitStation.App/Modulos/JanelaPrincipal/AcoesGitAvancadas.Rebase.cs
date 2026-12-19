using System.IO;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.App.Modulos.RebaseInterativo;
using GitStation.Core;
using GitStation.Core.Operacoes.RebaseInterativo;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Atalho do botão direito no histórico: reescreve um commit sem montar o plano na tela cheia.</summary>
public enum AtalhoDeRebase { EditarMensagem, SquashComAnterior, Descartar }

public sealed partial class AcoesGitAvancadas
{
    readonly HashSet<string> _fluxosDeRebase = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Abre a tela do rebase interativo. Se um rebase começado pelo app ficou pela metade neste projeto, abre nele.
    /// Ao fechar, o resumo vai para a Saída e a situação do projeto é lida de novo.
    /// </summary>
    public Task RebaseAsync(Projeto projeto, string? primeiroCommit = null, Func<Task>? recarregar = null) => ComRebaseAsync(projeto, async () =>
    {
        var repo = projeto.Caminho;
        if (await execucao.EmAndamentoAsync(repo) is { } emAndamento)
        {
            await AbrirRebaseAsync(new PedidoDoRebaseInterativo(projeto, null, emAndamento), recarregar);
            return;
        }
        var revisao = primeiroCommit is null ? await EscolherBaseAsync(projeto) : primeiroCommit + "^";
        if (revisao is null) return;
        var previa = await preparo.PrepararAsync(repo, revisao);
        if (!previa.EhOk)
        {
            await dialogos.MostrarErroAsync(previa.Erro);
            return;
        }
        if (primeiroCommit is not null && !previa.Valor.Plano.Commits.Any(c => c.Hash == primeiroCommit))
        {
            await dialogos.InformarAsync(Textos.Ler("InterfaceRebaseInterativo"), Textos.Ler("OperacaoEscolhaUmCommitQueFacaParte"));
            return;
        }
        await AbrirRebaseAsync(new PedidoDoRebaseInterativo(projeto, previa.Valor), recarregar);
    });

    async Task AbrirRebaseAsync(PedidoDoRebaseInterativo pedido, Func<Task>? recarregar)
    {
        if (await janelas.AbrirDialogoAsync(JanelaRebaseInterativo.Id, pedido) is string resumo) await RegistrarRebaseAsync(pedido.Projeto, resumo, recarregar);
    }

    async Task<string?> EscolherBaseAsync(Projeto projeto)
    {
        var commits = await git.PrimeirosCommitsDoRebaseAsync(projeto.Caminho);
        var opcoes = commits.ToDictionary(c => $"{c.Curto} · {c.Assunto}", c => $"{c.Hash}^", StringComparer.Ordinal);
        string[] rotulos = [.. opcoes.Keys];
        var padrao = rotulos.Length > 0 ? rotulos[Math.Min(2, rotulos.Length - 1)] : "";
        var resposta = await Perguntar(new(Textos.Ler("InterfaceRebaseInterativo"),
            Textos.Formatar("RebaseEscolherPrimeiroCommit", projeto.Nome),
            [new CampoEscolha("base", Textos.Ler("OperacaoPrimeiroCommitAEditarOuRevisao"), rotulos, padrao)],
            Textos.Ler("OperacaoMontarPlano"), Largura: 760, Altura: 350));
        return resposta is null ? null : opcoes.GetValueOrDefault(resposta.Texto("base"), resposta.Texto("base"));
    }

    /// <summary>
    /// Editar mensagem, squash com o anterior ou descartar um commit: um formulário curto e o rebase roda direto, com backup.
    /// Se parar (conflito), abre a tela do rebase na parada. A opção "revisar" abre o plano montado na tela cheia.
    /// </summary>
    public Task AtalhoDeRebaseAsync(Projeto projeto, string hash, AtalhoDeRebase atalho, Func<Task>? recarregar = null) => ComRebaseAsync(projeto, async () =>
    {
        var repo = projeto.Caminho;
        if (await execucao.EmAndamentoAsync(repo) is { } emAndamento)
        {
            await AbrirRebaseAsync(new PedidoDoRebaseInterativo(projeto, null, emAndamento), recarregar);
            return;
        }
        var previa = await preparo.PrepararAsync(repo, hash + (atalho == AtalhoDeRebase.SquashComAnterior ? "^^" : "^"));
        if (!previa.EhOk)
        {
            await dialogos.MostrarErroAsync(atalho == AtalhoDeRebase.SquashComAnterior ? new Erro(Textos.Ler("RebaseAtalhoSemAnterior"), previa.Erro.Causa) : previa.Erro);
            return;
        }
        var editor = new EditorDoPlano(previa.Valor);
        var posicao = editor.Passos.ToList().FindIndex(p => p.Hash == hash);
        if (posicao < 0 || atalho == AtalhoDeRebase.SquashComAnterior && posicao == 0)
        {
            await dialogos.InformarAsync(Textos.Ler("InterfaceRebaseInterativo"), Textos.Ler("OperacaoEscolhaUmCommitQueFacaParte"));
            return;
        }
        editor.DefinirAcao([posicao], atalho switch
        {
            AtalhoDeRebase.EditarMensagem => AcaoDoPasso.Reword,
            AtalhoDeRebase.SquashComAnterior => AcaoDoPasso.Squash,
            _ => AcaoDoPasso.Drop,
        });
        var resposta = await Perguntar(FormularioDoAtalho(previa.Valor, editor, hash, atalho));
        if (resposta is null) return;
        if (atalho != AtalhoDeRebase.Descartar)
            editor.DefinirMensagem(atalho == AtalhoDeRebase.EditarMensagem ? hash : editor.Passos[posicao - 1].Hash, resposta.Texto("mensagem"));
        if (resposta.Caixa("revisar"))
        {
            await AbrirRebaseAsync(new PedidoDoRebaseInterativo(projeto, previa.Valor, Plano: editor), recarregar);
            return;
        }
        await RodarAtalhoAsync(projeto, new PedidoDeRebase(previa.Valor, editor.Passos, editor.MensagensEditadas, new OpcoesDoRebase()), recarregar);
    });

    Task ComRebaseAsync(Projeto projeto, Func<Task> executar) => acoes.Proteger(async () =>
    {
        var caminho = CaminhoDoRebase(projeto.Caminho);
        if (_fluxosDeRebase.Contains(caminho))
        {
            var aberta = Application.Current.Windows.OfType<JanelaRebaseInterativo>().FirstOrDefault(j =>
                !j.Fechando && j.Repositorio is { } repo && StringComparer.OrdinalIgnoreCase.Equals(CaminhoDoRebase(repo), caminho));
            if (aberta is not null) ServicoDeJanelas.Restaurar(aberta);
            return;
        }
        if (coordenador.EmAndamento) return;

        _fluxosDeRebase.Add(caminho);
        try { await executar(); }
        finally { _fluxosDeRebase.Remove(caminho); }
    });

    static string CaminhoDoRebase(string repo) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));

    static PedidoDeFormulario FormularioDoAtalho(PreviaDoRebase previa, EditorDoPlano editor, string hash, AtalhoDeRebase atalho)
    {
        var commit = previa.Commits.First(c => c.Hash == hash);
        var aviso = previa.ExigePushForcado ? Textos.Formatar("RebaseAvisoPushForcadoDica", string.Join(", ", previa.Remotas)) : "";
        var campos = new List<CampoDeFormulario>();
        if (atalho == AtalhoDeRebase.Descartar)
            campos.Add(new CampoInformacao("commit", Textos.Ler("RebaseColunaCommit"), [$"{commit.Curto} · {commit.Autor} · {commit.Assunto}",
                Textos.Formatar("RebaseAtalhoDepois", previa.Commits.Count - 1), .. aviso.Length > 0 ? [aviso] : Array.Empty<string>()]));
        else
        {
            var grupo = editor.Resultado.Commits.First(c => c.Hash == hash || c.Juntos.Any(j => j.Hash == hash));
            campos.Add(new CampoTexto("mensagem", Textos.Ler("RebaseMensagemFinal"), grupo.Mensagem, VariasLinhas: true, Obrigatorio: true, Aviso: aviso));
        }
        campos.Add(new CampoCaixa("revisar", Textos.Ler("RebaseAtalhoRevisar"), Ajuda: Textos.Ler("RebaseAtalhoBackup")));
        var (titulo, confirmar) = atalho switch
        {
            AtalhoDeRebase.EditarMensagem => ("RebaseAtalhoEditarTitulo", "RebaseAtalhoSalvarMensagem"),
            AtalhoDeRebase.SquashComAnterior => ("RebaseAtalhoSquashTitulo", "RebaseAtalhoFazerSquash"),
            _ => ("RebaseAtalhoDescartarTitulo", "RebaseAtalhoDescartarCommit"),
        };
        return new(Textos.Formatar(titulo, commit.Curto), "", campos, Textos.Ler(confirmar), Largura: 640,
            Altura: atalho == AtalhoDeRebase.Descartar ? 360 : 460);
    }

    async Task RodarAtalhoAsync(Projeto projeto, PedidoDeRebase pedido, Func<Task>? recarregar)
    {
        var resultado = await execucao.IniciarAsync(projeto.Caminho, pedido);
        if (!resultado.EhOk)
        {
            await dialogos.MostrarErroAsync(resultado.Erro);
            return;
        }
        if (!resultado.Valor.Terminou && await execucao.EmAndamentoAsync(projeto.Caminho) is { } parado)
        {
            await AbrirRebaseAsync(new PedidoDoRebaseInterativo(projeto, null, parado), recarregar);
            return;
        }
        var estado = resultado.Valor;
        var resumo = estado.Situacao == SituacaoDoRebase.Concluido
            ? $"{Textos.Ler("RebaseConcluidoTitulo")}. {(estado.Backup.Length > 0 ? Textos.Formatar("RebaseConcluidoComBackup", estado.Backup) : "")}".Trim()
            : Textos.Ler("RebaseAbortadoTitulo");
        await RegistrarRebaseAsync(projeto, resumo, recarregar);
    }

    async Task RegistrarRebaseAsync(Projeto projeto, string resumo, Func<Task>? recarregar)
    {
        var saida = new SaidaProcesso(0, System.Text.Encoding.UTF8.GetBytes(resumo), [], TimeSpan.Zero);
        await ExecutarNoPainelAsync(projeto, "git.rebase", Textos.Ler("InterfaceRebaseInterativo"), _ => Task.FromResult(Resultado.Ok(saida)));
        if (recarregar is not null) await recarregar();
    }
}
