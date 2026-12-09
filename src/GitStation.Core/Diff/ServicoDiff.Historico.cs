using GitStation.Core.Historico;

namespace GitStation.Core.Diff;

public sealed partial class ServicoDiff
{
    public async Task<bool> LinhasLocaisCorrespondemAoCommitAsync(string repo, string revisao, string caminho, ArquivoTexto previa,
        CancellationToken cancelar = default)
    {
        var bruto = await LerObjetoAsync(repo, $"{revisao}:{caminho}", cancelar);
        return bruto.EhOk && !Codificacoes.Binario(bruto.Valor) && ArquivoTexto.De(bruto.Valor).Linhas.SequenceEqual(previa.Linhas, StringComparer.Ordinal);
    }

    public async Task<Resultado<string>> ConsultarLinhaAsync(string repo, string caminho, int numero,
        string? revisao, ArquivoTexto fonte, bool historico)
    {
        if (numero < 1 || numero > fonte.Linhas.Count) return Resultado.Falha<string>(Mensagens.Ler("DiffEscolhaLinha"));
        var gitRepo = Git.Em(repo).Config("core.quotePath", "false");
        var args = gitRepo.Comando("blame").Opcao("--line-porcelain").Opcao("-L", $"{numero},{numero}");
        if (revisao is null)
        {
            var texto = (fonte.TemBom ? "\uFEFF" : "") + EdicaoDaPasta.Texto(fonte);
            args = args.Opcao("--contents", "-").ComEntrada(fonte.Codificacao.GetBytes(texto));
        }
        else
        {
            var commit = await new ExploradorGit(git).ResolverAsync(repo, revisao);
            if (!commit.EhOk) return Resultado.Falha<string>(commit.Erro);
            args = args.Argumento(commit.Valor);
        }
        var autoria = await git.ExecutarAsync(args.Caminhos([caminho]));
        if (!autoria.EhOk) return Resultado.Falha<string>(autoria.Erro);
        var linhas = autoria.Valor.Texto.Split('\n');
        var cabecalho = linhas[0].Split(' ');
        var hash = cabecalho[0];
        if (hash.All(c => c == '0')) return Resultado.Ok(Mensagens.Ler("DiffLinhaSemCommit"));
        string Campo(string nome) => linhas.FirstOrDefault(l => l.StartsWith(nome + " ", StringComparison.Ordinal))?[(nome.Length + 1)..] ?? "";
        if (!historico) return Resultado.Ok($"{Campo("author")}\n{hash}\n{Campo("summary")}");
        var log = gitRepo.Comando("log").Opcao("--no-patch").Opcao("--format=%h  %as  %an  %s")
            .Opcao("-L", $"{cabecalho[1]},{cabecalho[1]}:{Campo("filename")}").Opcao("--end-of-options").Argumento(hash);
        return (await git.ExecutarAsync(log)).Mapear(s => s.Texto.TrimEnd());
    }
}
