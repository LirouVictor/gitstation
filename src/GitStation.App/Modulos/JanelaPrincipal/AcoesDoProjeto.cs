using GitStation.App.Localizacao;
using System.Diagnostics;
using GitStation.App.Modulos.OperacoesLote;
using System.IO;
using System.Windows;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.Comandos;
using GitStation.Core.Configuracoes;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.DefinirOrigin;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Operacoes.Sync;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// O que o botão direito de um projeto faz: ações do dia a dia só nele (sem mexer nas marcações do usuário), diff das alterações,
/// pasta, terminal, copiar branch/hash/PR/URL e definir o origin.
/// </summary>
public sealed class AcoesDoProjeto(
    IProjetos projetos, CoordenadorDeOperacoes coordenador, ICatalogoDeComandos catalogo, AcoesGit acoes, SaidaDeOperacoes saida,
    IServicoDeDialogos dialogos, ServicoDeConfiguracoes configuracoes, JanelaDiff.Fabrica diff, CopiaDosMarcados copia, IGit git,
    DefinirOriginEmLote definirOrigin, AcoesDeReset reset, IServicoDeJanelas janelas, ControlarOperacaoEmAndamento emAndamento,
    JanelaConflito.Fabrica conflitos, AcoesGitAvancadas avancadas, Worktrees.AcoesDeWorktrees worktrees)
{
    public AcoesGitAvancadas Avancadas { get; } = avancadas;

    public Worktrees.AcoesDeWorktrees Worktrees { get; } = worktrees;
    /// <summary>Ações do dia a dia oferecidas "só neste projeto" na ordem do menu (id do catálogo, nome).</summary>
    public static readonly IReadOnlyList<(string Id, string Nome)> SoNeste =
    [
        ("git.fetch", "Fetch"), ("git.pull", "Pull"), ("git.pull-rebase", Textos.Ler("ComandoPullComRebase")), (SyncEmLote.IdDaAcao, Textos.Ler("ComandoPullComStash")),
        ("git.commit", "Commit"), ("git.push", "Push"), ("git.merge", "Merge"),
    ];

    public string? MotivoParaMarcar => coordenador.EmAndamento ? Textos.Ler("ComandoAguardeAOperacaoTerminar") : null;

    string FerramentaDeDiff => FerramentasDeDiff.Normalizar(configuracoes.Atual.Git.FerramentaDeDiff);

    public string NomeDaFerramentaDeDiff => FerramentasDeDiff.Nome(FerramentaDeDiff);

    /// <summary>Ícone do comando no catálogo, o mesmo da pílula e da paleta.</summary>
    public string IconeDoComando(string id) => catalogo.Obter(id)?.Icone ?? "ArrowRight";

    /// <summary>Por que a ação não pode rodar agora (nulo se pode): operação em curso ou comando que o catálogo ainda não tem.</summary>
    public string? MotivoDoComando(string id)
    {
        if (catalogo.Obter(id) is not { } comando) return Textos.Ler("ComandoEmBreve");
        return coordenador.EmAndamento ? Textos.Ler("ComandoAguardeAOperacaoTerminar") : null;
    }

    /// <summary>Roda o comando só neste projeto: marca só ele, executa e devolve as marcações como estavam.</summary>
    public Task RodarSoNesteAsync(Projeto projeto, string idDoComando) => acoes.Proteger(async () =>
    {
        if (MotivoDoComando(idDoComando) is not null) return;
        await ComSomenteAsync(projeto, () => catalogo.Obter(idDoComando)!.ExecutarAsync());
    });

    public void MarcarSo(Projeto projeto)
    {
        if (coordenador.EmAndamento) return;
        foreach (var outro in projetos.Todos.Concat(projetos.Worktrees)) projetos.Marcar(outro.Caminho, outro.Caminho.Equals(projeto.Caminho, StringComparison.OrdinalIgnoreCase));
    }

    public Task DefinirOriginAsync(Projeto projeto) =>
        acoes.Proteger(() => ComSomenteAsync(projeto, () => acoes.Rodar(definirOrigin, new OpcoesDeDefinirOrigin())));

    public Task VerDiffAsync(Projeto projeto) => acoes.Proteger(async () =>
    {
        var ferramenta = FerramentaDeDiff;
        if (ferramenta == FerramentasDeDiff.Interno) AbrirDiffInterno(projeto);
        else await AbrirDiffExternoAsync(projeto, ferramenta);
    });

    public Task ResetAsync(Projeto projeto) => reset.AbrirAsync(projeto);

    public Task VerDiffDosMarcadosAsync() => acoes.Proteger(async () =>
    {
        var marcados = projetos.Marcados.ToArray();
        if (marcados.Length == 0) return;

        var ferramenta = FerramentaDeDiff;
        if (ferramenta == FerramentasDeDiff.Interno)
            diff.AbrirDosProjetosMarcados(marcados, Application.Current.MainWindow);
        else
            foreach (var projeto in marcados)
                await AbrirDiffExternoAsync(projeto, ferramenta);
    });

    Task AbrirDiffExternoAsync(Projeto projeto, string ferramenta) =>
        ferramenta switch
        {
            FerramentasDeDiff.Tortoise => AbrirTortoiseAsync(projeto, "repostatus"),
            FerramentasDeDiff.Personalizada => diff.AbrirAsync(new(projeto.Caminho), Application.Current.MainWindow),
            _ => AbrirWinMergeAsync(projeto),
        };

    public void AbrirHistorico(Projeto projeto) =>
        janelas.Abrir(GitStation.App.Modulos.CherryPick.CherryPickModulo.JanelaDeConsulta, projeto);

    public void Explorar(Projeto projeto, bool reflog = false) =>
        janelas.Abrir(reflog ? JanelaExploradorGit.IdReflog : JanelaExploradorGit.Id, new PedidoExploradorGit(projeto, Reflog: reflog));

    /// <summary>Continua, pula ou aborta o rebase/cherry-pick/revert/merge que ficou pela metade neste projeto.</summary>
    public Task ControlarEmAndamentoAsync(Projeto projeto, PassoDaOperacao passo) =>
        acoes.Proteger(() => acoes.Rodar(emAndamento, new PedidoDeControle(projeto, passo)));

    public Task ResolverConflitosAsync(Projeto projeto) => conflitos.AbrirAsync(projeto.Caminho, Application.Current.MainWindow);

    public Task AbrirPastaAsync(Projeto projeto) => acoes.Proteger(() =>
    {
        if (!Directory.Exists(projeto.Caminho)) return dialogos.InformarAsync(Textos.Ler("ProjPastaNaoEncontrada"), Textos.Formatar("ProjPastaNaoExisteMais", projeto.Caminho));
        Iniciar(new ProcessStartInfo("explorer.exe", $"\"{projeto.Caminho}\"") { UseShellExecute = false });
        return Task.CompletedTask;
    });

    public Task AbrirTerminalAsync(Projeto projeto) => acoes.Proteger(() =>
    {
        var wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
        ProcessStartInfo info;
        if (File.Exists(wt))
        {
            info = new ProcessStartInfo(wt) { UseShellExecute = false };
            info.ArgumentList.Add("-d");
            info.ArgumentList.Add(projeto.Caminho);
        }
        else
        {
            info = new ProcessStartInfo("cmd.exe") { WorkingDirectory = projeto.Caminho, UseShellExecute = false };
        }

        Iniciar(info);
        return Task.CompletedTask;
    });

    public void CopiarCaminho(Projeto projeto) => Copiar(projeto.Caminho, Textos.Ler("ProjCaminhoCopiado"));

    public void CopiarTexto(string texto, string aviso) => Copiar(texto, aviso);

    /// <summary>Roda uma ação de lote só neste projeto e devolve as marcações como estavam (telas que agem num projeto só).</summary>
    public Task SoNesteAsync(Projeto projeto, Func<Task> acao) => ComSomenteAsync(projeto, acao);

    public void CompararBranches(Projeto projeto, string? destino = null) =>
        janelas.Abrir(Branches.JanelaCompararBranches.Id, new Branches.PedidoDeComparacao(projeto, destino));

    public void AbrirBranches(Projeto projeto) => janelas.Abrir(GitStation.App.Modulos.Branches.JanelaDeBranches.Id, projeto);

    public Task CopiarAsync(Projeto projeto, TipoDeCopia tipo) => acoes.Proteger(async () =>
    {
        var linhas = await copia.ColetarAsync(tipo, [projeto]);
        var texto = linhas[0][(projeto.Nome.Length + 2)..];
        if (texto == Core.Localizacao.Mensagens.Ler("CopiaIndisponivel") || texto == "(detached HEAD)")
        {
            acoes.Avisar(Textos.Ler("Copiar"), Textos.Formatar("ProjValorIndisponivel", projeto.Nome), false);
            return;
        }

        Copiar(texto, tipo switch
        {
            TipoDeCopia.Branches => Textos.Formatar("ProjBranchCopiada", texto),
            TipoDeCopia.Hashes => Textos.Formatar("ProjHashCopiado", texto[..Math.Min(9, texto.Length)]),
            TipoDeCopia.LinksDePr => Textos.Ler("ProjLinkPrCopiado"),
            _ => Textos.Ler("ProjUrlCopiada"),
        });
    });

    async Task ComSomenteAsync(Projeto projeto, Func<Task> acao)
    {
        var antes = projetos.Marcados.Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        MarcarSo(projeto);
        try
        {
            await acao();
        }
        finally
        {
            foreach (var p in projetos.Todos.Concat(projetos.Worktrees)) projetos.Marcar(p.Caminho, antes.Contains(p.Caminho));
        }
    }

    void AbrirDiffInterno(Projeto projeto)
    {
        if (!Directory.Exists(projeto.Caminho))
        {
            acoes.Avisar(Textos.Ler("InterfaceVerDiff"), Textos.Formatar("ProjPastaNaoExisteNome", projeto.Nome), true);
            return;
        }

        Application.Current.Dispatcher.Invoke(() =>
        {
            var janela = diff.Criar(projeto.Caminho);
            GitStation.App.Controles.ServicoDeJanelas.CentralizarNaDona(janela, Application.Current.MainWindow);
            janela.Show();
        });
    }

    async Task AbrirTortoiseAsync(Projeto projeto, string comando)
    {
        var exe = FerramentasExternasDeDiff.TortoiseProc(configuracoes.Atual.Caminhos.TortoiseGit);
        if (exe is null)
        {
            await dialogos.InformarAsync(Textos.Ler("ProjTortoiseNaoEncontrado"), Textos.Ler("ProjTortoiseInstale"));
            return;
        }

        var argumentos = comando == "log" ? $"/command:log /path:\"{projeto.Caminho}\"" : FerramentasExternasDeDiff.ArgumentosDoTortoise(projeto.Caminho);
        Iniciar(new ProcessStartInfo(exe, argumentos) { UseShellExecute = false });
    }

    async Task AbrirWinMergeAsync(Projeto projeto)
    {
        var exe = FerramentasExternasDeDiff.WinMergeExe(configuracoes.Atual.Caminhos.WinMerge);
        if (exe is null)
        {
            await dialogos.InformarAsync(Textos.Ler("ProjWinMergeNaoEncontrado"), Textos.Ler("ProjWinMergeInstale"));
            return;
        }

        var status = (await git.ExecutarBrutoAsync(Git.Em(projeto.Caminho).Comando("status").Opcao("--porcelain"))).Linhas();
        var novos = status.Count(l => l.StartsWith("??", StringComparison.Ordinal));
        if (status.Count - novos == 0)
        {
            acoes.Avisar(Textos.Ler("InterfaceVerDiff"), Textos.Formatar("ProjNenhumVersionado", projeto.Nome) + (novos > 0 ? Textos.Formatar("ProjNovosForaDoWinMerge", Core.Plural.De(novos, "ArquivosNovos")) : ""), false);
            return;
        }

        saida.Escrever(Textos.Formatar("ProjAbrindoWinMerge", projeto.Nome), TipoDeLinha.Fraco);
        // o git difftool só termina quando o WinMerge fecha: roda sem segurar a tela
        Task.Run(async () =>
        {
            var comando = Git.Em(projeto.Caminho).Config("difftool.gitstation-winmerge.cmd", FerramentasExternasDeDiff.ComandoDoWinMerge(exe))
                .Comando("difftool").Opcao("--dir-diff").Opcao("-y").Opcao("--tool=gitstation-winmerge").Argumento("HEAD").ComTimeout(TimeSpan.FromHours(8));
            var resultado = await git.ExecutarBrutoAsync(comando);
            if (!resultado.Sucesso) saida.Escrever(Textos.Formatar("ProjWinMergeNaoAbriu", projeto.Nome, resultado.TextoErro.Trim()), TipoDeLinha.Erro);
        }).SemEsperar();
    }

    void Copiar(string texto, string aviso)
    {
        try
        {
            Application.Current.Dispatcher.Invoke(() => Clipboard.SetText(texto));
            acoes.Avisar(Textos.Ler("Copiar"), aviso, false);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            acoes.Avisar(Textos.Ler("Copiar"), Textos.Ler("ProjAreaOcupada"), true);
        }
    }

    public void AbrirPullRequest(Uri url) => Iniciar(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });

    void Iniciar(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            acoes.Avisar(Textos.Ler("ProjNaoAbriu"), ex.Message, true);
        }
    }
}
