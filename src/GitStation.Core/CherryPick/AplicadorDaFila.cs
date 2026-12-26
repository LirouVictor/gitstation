namespace GitStation.Core.CherryPick;

/// <summary>
/// Aplica um item: <c>cherry-pick -x --empty=drop</c>. O estado do item fica Aplicado, Pulado (já existe no destino ou é merge), Conflito (git em cherry-pick em andamento) ou Erro.
/// </summary>
public sealed class AplicadorDaFila(IGit git, ConsultasGit consultas)
{
    /// <summary>Por que a fila não pode rodar com o Git instalado (<c>--empty=drop</c>); nulo se pode.</summary>
    public async Task<Erro?> ConferirGitAsync(CancellationToken cancelar = default) => (await VersaoGit.LerAsync(git, cancelar)).ErroDoCherryPick;

    public async Task AplicarAsync(ItemDaFila item, Action salvar, CancellationToken cancelar = default)
    {
        var repo = item.Caminho;
        if (!await consultas.RefVerificaAsync(repo, item.Hash + "^{commit}", cancelar))
        {
            Definir(item, EstadoDoItem.Erro, Mensagens.Ler("FilaCommitNaoEncontrado"));
            return;
        }

        var pais = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-list").Opcao("--parents").Opcao("-n", "1").Argumento(item.Hash), cancelar)).PrimeiraLinha();
        if (pais.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 2)
        {
            Definir(item, EstadoDoItem.Pulado, Mensagens.Ler("FilaCommitDeMerge"));
            return;
        }

        if (await JaAplicadoAsync(repo, item.Hash, cancelar))
        {
            Definir(item, EstadoDoItem.Pulado, Mensagens.Ler("FilaConteudoJaExiste"));
            return;
        }

        var antes = await HeadAsync(repo, cancelar);
        if (antes.Length == 0)
        {
            Definir(item, EstadoDoItem.Erro, Mensagens.Ler("FilaSemHeadAntes"));
            return;
        }
        (item.HeadAntes, item.HeadAplicado) = (antes, "");
        salvar();
        var resultado = await git.ExecutarAsync(Git.Em(repo).Comando("cherry-pick").Opcao("-x").Opcao("--empty=drop").Argumento(item.Hash), cancelar);
        if (resultado.EhOk) await AposSucessoAsync(item, antes, cancelar);
        else await AposFalhaAsync(item, resultado.Erro, cancelar);
    }

    // Mesmo patch já no destino (outro hash): git cherry marca com "-".
    async Task<bool> JaAplicadoAsync(string repo, string hash, CancellationToken cancelar)
    {
        if (!await consultas.RefVerificaAsync(repo, hash + "^", cancelar)) return false;
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("cherry").Argumento("HEAD").Argumento(hash).Argumento(hash + "^"), cancelar);
        return saida.Linhas().Any(l => l.StartsWith("- ", StringComparison.Ordinal));
    }

    async Task AposSucessoAsync(ItemDaFila item, string antes, CancellationToken cancelar)
    {
        var depois = await HeadAsync(item.Caminho, cancelar);
        if (depois == antes) Definir(item, EstadoDoItem.Pulado, Mensagens.Ler("FilaConteudoJaExiste"));
        else
        {
            item.HeadAplicado = depois;
            Definir(item, EstadoDoItem.Aplicado, Mensagens.Ler("FilaAplicado"));
        }
    }

    async Task AposFalhaAsync(ItemDaFila item, Erro erro, CancellationToken cancelar)
    {
        var repo = item.Caminho;
        if (await consultas.RefVerificaAsync(repo, "CHERRY_PICK_HEAD", cancelar))
        {
            var arquivos = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("diff").Opcao("--name-only").Opcao("--diff-filter=U"), cancelar)).Linhas();
            if (arquivos.Count > 0)
            {
                item.Arquivos = [.. arquivos];
                Definir(item, EstadoDoItem.Conflito, Plural.De(arquivos.Count, "ArquivosEmConflito"));
                return;
            }
        }

        var primeira = erro.ToString().Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? Mensagens.Ler("FilaFalhaNoCherryPick");
        Definir(item, EstadoDoItem.Erro, primeira.Length > 140 ? primeira[..137] + "..." : primeira);
    }

    async Task<string> HeadAsync(string repo, CancellationToken cancelar) =>
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Argumento("HEAD"), cancelar)).PrimeiraLinha();

    static void Definir(ItemDaFila item, EstadoDoItem estado, string detalhe) => (item.Estado, item.Detalhe) = (estado, detalhe);
}
