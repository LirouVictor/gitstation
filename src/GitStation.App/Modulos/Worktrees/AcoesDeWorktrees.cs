using System.Diagnostics;
using System.IO;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Localizacao;
using GitStation.Core.Configuracoes;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Worktrees;

namespace GitStation.App.Modulos.Worktrees;

/// <summary>O que a nova worktree abre já escolhido (menu do histórico, da janela Branches, do checkout recusado).</summary>
public sealed record PedidoDaNovaWorktree(Projeto Principal, ModoDaWorktree Modo = ModoDaWorktree.NovaBranch, string Branch = "", string Base = "");

/// <summary>O diálogo devolve o plano já validado; a criação refaz o plano e recusa se mudou.</summary>
public sealed record RespostaDaNovaWorktree(PlanoDeWorktree Plano, string DepoisDeCriar);

public sealed record PedidoDeRemocao(PreviaDaRemocao Previa);

/// <summary>
/// Coordena as worktrees no App: abre as janelas, passa cada ação pelo coordenador (uma operação por vez, log na Saída, grade
/// relida no fim) e faz o "depois de criar" (editor, pasta). As regras ficam no Core (<c>GitStation.Core.Worktrees</c>).
/// </summary>
public sealed class AcoesDeWorktrees(IProjetos projetos, IConfiguracaoDeProjetos configuracao, IServicoDeJanelas janelas,
    IServicoDeDialogos dialogos, CoordenadorDeOperacoes coordenador, AcoesGit acoes, CriacaoDeWorktree criacao,
    RemocaoDeWorktree remocao, GitAvancado avancado, PreferenciasDeWorktrees preferencias, NovaWorktreeEmLote lote,
    RemoverWorktreesEmLote removerLote, EditorDeCodigo editor)
{
    public EditorDeCodigo Editor => editor;

    /// <summary>A janela principal seleciona a linha da pasta (expandindo o principal) quando alguém pede "Ir para a worktree".</summary>
    public event Action<string>? IrParaPasta;

    public bool Ocupado => coordenador.EmAndamento;

    /// <summary>O projeto principal de uma worktree (o do app, se está nele); o próprio projeto se ele já é o principal.</summary>
    public Projeto PrincipalDe(Projeto projeto)
    {
        if (!projeto.EhWorktree) return projeto;
        return projetos.Todos.FirstOrDefault(p => GitAvancado.MesmaPasta(p.Caminho, projeto.WorktreeDe))
            ?? new Projeto(Path.GetFileName(projeto.WorktreeDe.TrimEnd('\\', '/')), projeto.WorktreeDe);
    }

    /// <summary>Projeto de uma pasta de worktree (a linha do app, se existe; senão um avulso ligado ao principal).</summary>
    public Projeto ProjetoDaPasta(Projeto principal, WorktreeGit worktree)
    {
        if (worktree.Principal) return principal;
        return projetos.Worktrees.FirstOrDefault(w => GitAvancado.MesmaPasta(w.Caminho, worktree.Caminho))
            ?? new Projeto(worktree.Nome, worktree.Caminho, principal.Grupos) { WorktreeDe = principal.Caminho };
    }

    public Task AbrirJanelaAsync(Projeto projeto) => acoes.Proteger(() =>
    {
        janelas.Abrir(JanelaDeWorktrees.Id, PrincipalDe(projeto));
        return Task.CompletedTask;
    });

    public void IrPara(string pasta) => IrParaPasta?.Invoke(pasta);

    /// <summary>Checkout recusado porque a branch está aberta em outra worktree: oferece ir para ela (a linha na grade).</summary>
    public async Task OferecerIrParaAsync(string pasta, string branch)
    {
        if (await dialogos.ConfirmarAsync(new Previa(Textos.Ler("WorktreeIrParaEssa"), Textos.Formatar("WorktreeIrParaEssaMensagem", branch, pasta), [])))
            IrPara(pasta);
    }

    /// <summary>Abre o diálogo da nova worktree e cria. Devolve a pasta criada (nula se cancelou ou falhou).</summary>
    public async Task<string?> NovaAsync(PedidoDaNovaWorktree pedido)
    {
        string? criada = null;
        await acoes.Proteger(async () =>
        {
            if (coordenador.EmAndamento) return;
            if (await janelas.AbrirDialogoAsync(JanelaNovaWorktree.Id, pedido with { Principal = PrincipalDe(pedido.Principal) })
                is not RespostaDaNovaWorktree resposta) return;
            var plano = resposta.Plano;
            preferencias.Lembrar(plano.Pedido.Repo, plano.Pedido.Copiar, resposta.DepoisDeCriar);
            var resultado = await ExecutarAsync(pedido.Principal, Textos.Ler("WorktreeNova"), false, ct => criacao.CriarAsync(plano, ct),
                c => c.Avisos.Count == 0 ? c.Pasta : string.Join(Environment.NewLine, new[] { c.Pasta }.Concat(c.Avisos)));
            if (resultado is null) return;
            criada = resultado.Pasta;
            if (resultado.Avisos.Count > 0)
                await dialogos.InformarAsync(Textos.Ler("WorktreeCopiaComAvisos"), string.Join(Environment.NewLine, resultado.Avisos));
            await DepoisAsync(resposta.DepoisDeCriar, resultado.Pasta);
            IrPara(resultado.Pasta);
        });
        return criada;
    }

    /// <summary>Nova worktree nos marcados (worktree marcada conta como o seu principal), com a prévia por projeto.</summary>
    public Task NovaEmLoteAsync() => acoes.Proteger(async () =>
    {
        var repositorios = NovaWorktreeEmLote.Repositorios(projetos.Marcados);
        if (repositorios.Count == 0 || coordenador.EmAndamento) return;
        if (await janelas.AbrirDialogoAsync(JanelaNovaWorktreeEmLote.Id, new PedidoDaNovaWorktreeEmLote(repositorios))
            is not RespostaDaNovaWorktreeEmLote resposta) return;
        foreach (var (principal, copiar) in resposta.Opcoes.Copiar) preferencias.Lembrar(principal, copiar, preferencias.DepoisDeCriar);
        var criadas = new List<string>();
        await acoes.Rodar(lote, resposta.Opcoes, resumo => criadas.AddRange(resumo.Itens.Where(i => i.Resultado.Dados is not null).Select(i => i.Resultado.Dados!.Pasta)));
        if (resposta.AbrirNoEditor && criadas.Count > 0) await AbrirNoEditorAsync(resposta.Opcoes.PastaMae);
        if (criadas.Count > 0) IrPara(criadas[0]);
    });

    /// <summary>Remover as worktrees marcadas; as alterações de cada pasta vão para um stash do repositório.</summary>
    public Task RemoverEmLoteAsync() => acoes.Proteger(async () =>
    {
        if (coordenador.EmAndamento) return;
        await acoes.Rodar(removerLote, new OpcoesDeRemocaoEmLote());
    });

    async Task DepoisAsync(string depois, string pasta)
    {
        if (depois == DepoisDeCriarWorktree.Editor) await AbrirNoEditorAsync(pasta);
        else if (depois == DepoisDeCriarWorktree.Pasta) AbrirPasta(pasta);
    }

    /// <summary>Prévia de remoção (alterados, commits não enviados, operação pela metade), o diálogo e a remoção revalidada.</summary>
    public async Task<bool> RemoverAsync(Projeto principal, string pasta)
    {
        var removida = false;
        await acoes.Proteger(async () =>
        {
            if (coordenador.EmAndamento) return;
            var repo = PrincipalDe(principal).Caminho;
            var previa = await remocao.PreverAsync(repo, pasta);
            if (!previa.EhOk)
            {
                await dialogos.MostrarErroAsync(previa.Erro);
                return;
            }
            if (await janelas.AbrirDialogoAsync(JanelaRemoverWorktree.Id, new PedidoDeRemocao(previa.Valor)) is not OpcoesDeRemocao opcoes) return;
            removida = await ExecutarAsync(PrincipalDe(principal), Textos.Ler("WorktreeRemover"), false,
                ct => remocao.RemoverAsync(previa.Valor, opcoes, ct), DescreverRemocao) is not null;
        });
        return removida;
    }

    static string DescreverRemocao(WorktreeRemovida r)
    {
        List<string> partes = [r.Stash.Length > 0 ? Mensagens.Formatar("WorktreeRemovidaComStash", r.Stash) : Mensagens.Ler("WorktreeRemovida")];
        if (r.Backup.Length > 0) partes.Add(Textos.Formatar("WorktreeBackupCriado", r.Backup));
        return string.Join(" ", partes);
    }

    public async Task<bool> BloquearAsync(Projeto principal, WorktreeGit worktree, bool bloquear, string motivo)
    {
        var nome = Textos.Ler(bloquear ? "OperacaoBloquearWorktree" : "OperacaoDesbloquearWorktree");
        var repo = PrincipalDe(principal);
        return await ExecutarAsync(repo, nome, false, ct => avancado.BloquearWorktreeAsync(repo.Caminho, worktree.Caminho, bloquear, motivo, ct),
            _ => worktree.Nome) is not null;
    }

    /// <summary>"Limpar registro sem pasta": mostra o que o prune vai tirar e confere na hora que é o mesmo conjunto.</summary>
    public async Task<bool> LimparRegistrosAsync(Projeto principal)
    {
        var repo = PrincipalDe(principal);
        var sem = await remocao.SemPastaAsync(repo.Caminho);
        if (!sem.EhOk)
        {
            await dialogos.MostrarErroAsync(sem.Erro);
            return false;
        }
        if (sem.Valor.Count == 0)
        {
            await dialogos.InformarAsync(Textos.Ler("WorktreeLimparRegistros"), Mensagens.Ler("WorktreeNadaParaLimpar"));
            return false;
        }
        var previa = new Previa(Textos.Ler("WorktreeLimparRegistros"), Textos.Ler("WorktreeLimparRegistrosMensagem"),
            [.. sem.Valor.Select(w => w.Caminho)]);
        if (!await dialogos.ConfirmarAsync(previa)) return false;
        return await ExecutarAsync(repo, Textos.Ler("WorktreeLimparRegistros"), false, ct => remocao.LimparRegistrosAsync(repo.Caminho, sem.Valor, ct),
            s => s.Texto.Trim()) is not null;
    }

    /// <summary>"Adicionar o principal ao app": a worktree solta passa a aparecer embaixo dele.</summary>
    public async Task AdicionarPrincipalAsync(Projeto worktree)
    {
        if (!worktree.EhWorktree) return;
        var catalogo = configuracao.Catalogo;
        if (catalogo.Repositorios.Contains(worktree.WorktreeDe, StringComparer.OrdinalIgnoreCase)) return;
        var salvo = configuracao.Salvar(catalogo with { Repositorios = [.. catalogo.Repositorios, worktree.WorktreeDe] });
        if (!salvo.EhOk) await dialogos.MostrarErroAsync(salvo.Erro);
    }

    // DialogosDiff: o resumo de um item só não abre (a janela já mostra o resultado); erro vem de volta para quem chamou.
    async Task<T?> ExecutarAsync<T>(Projeto destino, string nome, bool destrutiva, Func<CancellationToken, Task<Resultado<T>>> executar,
        Func<T, string> descrever) where T : class
    {
        var operacao = new OperacaoDeWorktree<T>(projetos, new DialogosDiff(), coordenador, destino, nome, destrutiva, executar, descrever);
        var resultado = await coordenador.ExecutarAsync(operacao, default);
        Erro? erro = resultado is null ? new(Textos.Ler("OperacaoJaHaUmaOperacaoEmAndamento"))
            : !resultado.EhOk ? resultado.Erro
            : resultado.Valor.Itens.Count == 0 ? Erro.Cancelado
            : resultado.Valor.Itens[0].Resultado.Erro;
        if (erro is null) return resultado!.Valor.Itens[0].Resultado.Dados;
        if (erro != Erro.Cancelado) await dialogos.MostrarErroAsync(erro);
        return null;
    }

    public static void AbrirPasta(string pasta)
    {
        if (Directory.Exists(pasta)) Iniciar(new ProcessStartInfo("explorer.exe", $"\"{pasta}\"") { UseShellExecute = false });
    }

    /// <summary>O editor configurado (ou o VS Code); sem nenhum, abre a pasta. Executável configurado que sumiu mostra o erro.</summary>
    public async Task AbrirNoEditorAsync(string pasta)
    {
        var aberto = Editor.Abrir(pasta);
        if (!aberto.EhOk) await dialogos.MostrarErroAsync(aberto.Erro);
    }

    static void Iniciar(ProcessStartInfo info)
    {
        using var processo = Process.Start(info);
    }
}

/// <summary>
/// O editor que abre as pastas: o executável de Configurações &gt; Caminhos ou, vazio, o VS Code desta máquina. Sem nenhum dos dois,
/// "Abrir no editor" abre a pasta.
/// </summary>
public sealed class EditorDeCodigo(ServicoDeConfiguracoes configuracoes)
{
    /// <summary>O executável que vai abrir a pasta (nulo se nenhum serve). O configurado que sumiu devolve nulo, não o VS Code.</summary>
    public string? Executavel => configuracoes.Atual.Caminhos.Editor is { Length: > 0 } configurado
        ? (EditorDaPasta.Validar(configurado) is null ? configurado : null)
        : VsCode();

    public bool Existe => Executavel is not null;

    /// <summary>Nome para os textos ("VS Code", "idea64"…).</summary>
    public string Nome => configuracoes.Atual.Caminhos.Editor is { Length: > 0 } configurado ? Path.GetFileNameWithoutExtension(configurado) : "VS Code";

    /// <summary>Abre a pasta no editor; sem editor, abre a pasta no Explorer. Falha se o executável configurado não existe mais.</summary>
    public Resultado<Nada> Abrir(string pasta)
    {
        if (!Directory.Exists(pasta)) return Resultado.Ok();
        var caminhos = configuracoes.Atual.Caminhos;
        if (EditorDaPasta.Validar(caminhos.Editor) is { } erro) return Resultado.Falha<Nada>(erro);
        if (Executavel is not { } editor)
        {
            AcoesDeWorktrees.AbrirPasta(pasta);
            return Resultado.Ok();
        }
        var info = new ProcessStartInfo(editor) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = pasta };
        foreach (var argumento in caminhos.Editor.Length > 0 ? EditorDaPasta.Argumentos(caminhos.ArgumentosDoEditor, pasta) : [pasta])
            info.ArgumentList.Add(argumento);
        try
        {
            using var processo = Process.Start(info);
            return Resultado.Ok();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return Resultado.Falha<Nada>(new Erro(Textos.Formatar("EditorNaoAbriu", Path.GetFileName(editor)), ex.Message));
        }
    }

    /// <summary>VS Code: instalação do usuário, a da máquina ou o <c>code</c> do PATH.</summary>
    public static string? VsCode()
    {
        string[] candidatos =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Microsoft VS Code\Code.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft VS Code\Code.exe"),
        ];
        if (candidatos.FirstOrDefault(File.Exists) is { } instalado) return instalado;
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        // O PATH tem <instalação>\bin\code.cmd; abre o Code.exe ao lado, porque passar uma pasta com & ou % por um .cmd
        // deixaria o cmd interpretar o caminho.
        return path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => File.Exists(Path.Combine(p, "code.cmd")))
            .Select(p => Path.GetFullPath(Path.Combine(p, "..", "Code.exe"))).FirstOrDefault(File.Exists);
    }
}
