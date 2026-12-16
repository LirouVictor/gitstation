using System.Text;

namespace GitStation.Core.Operacoes.Patch;

public sealed partial class LeitorDePatch
{
    /// <summary>
    /// O arquivo como está e como fica com o patch. O resultado vem de um <c>git apply</c> numa pasta temporária com uma cópia
    /// do arquivo (o repositório não muda). Se o patch não encaixa, os dois lados são só os trechos do patch.
    /// </summary>
    public async Task<Resultado<ConteudoDoArquivoDoPatch>> ConteudoAsync(string repo, byte[] patch, ArquivoDoPatch arquivo, DestinoDoPatch destino,
        CancellationToken cancelar = default)
    {
        var secoes = TextoDoPatch.Secoes(patch);
        var trecho = arquivo.Secoes.Count > 0 ? [.. arquivo.Secoes.SelectMany(i => secoes[i])] : patch;
        var origem = arquivo.Antigo ?? arquivo.Caminho;
        var antes = arquivo.Novo ? null : await LerAtualAsync(repo, origem, destino, cancelar);
        if (arquivo.Binario || arquivo.Encaixe is EncaixeDoArquivo.NaoEncaixa or EncaixeDoArquivo.Conflito)
            return Resultado.Ok(SoTrechos(trecho));

        using var pasta = PastaTemporaria.Criar();
        if (pasta.Dentro(origem) is not { } copia || pasta.Dentro(arquivo.Caminho) is not { } destinoNaCopia) return Resultado.Ok(SoTrechos(trecho));
        if (antes is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copia)!);
            await File.WriteAllBytesAsync(copia, antes, cancelar);
        }
        // Repositório próprio: fora de um, o git procuraria um repositório nas pastas de cima e aplicaria nele.
        if (!(await git.ExecutarBrutoAsync(Git.Em(pasta.Caminho).Comando("init").Opcao("-q"), cancelar)).Sucesso) return Resultado.Ok(SoTrechos(trecho));
        var autocrlf = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("config").Opcao("--get").Argumento("core.autocrlf"), cancelar)).PrimeiraLinha().Trim();
        using var arquivoDoTrecho = ArquivoTemporario.Com(trecho);
        var args = Git.Em(pasta.Caminho);
        if (autocrlf.Length > 0) args = args.Config("core.autocrlf", autocrlf);
        args = args.Comando("apply").Opcao("--whitespace=nowarn");
        if (arquivo.Secoes.Count == 0) args = args.Opcao("--include=" + arquivo.Caminho);
        var aplicou = await git.ExecutarBrutoAsync(args.Argumento(arquivoDoTrecho.Caminho), cancelar);
        if (!aplicou.Sucesso) return Resultado.Ok(SoTrechos(trecho));
        var depois = File.Exists(destinoNaCopia) ? await File.ReadAllBytesAsync(destinoNaCopia, cancelar) : null;
        return Resultado.Ok(new ConteudoDoArquivoDoPatch(antes, depois, false));
    }

    async Task<byte[]?> LerAtualAsync(string repo, string caminho, DestinoDoPatch destino, CancellationToken cancelar)
    {
        if (destino == DestinoDoPatch.SoStaging)
        {
            var indice = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("cat-file").Argumento("blob").Argumento(":" + caminho), cancelar);
            return indice.Sucesso ? indice.Saida : null;
        }
        var completo = Path.GetFullPath(Path.Combine(repo, caminho.Replace('/', Path.DirectorySeparatorChar)));
        return File.Exists(completo) ? await File.ReadAllBytesAsync(completo, cancelar) : null;
    }

    /// <summary>Os trechos do patch lado a lado: contexto nos dois, "-" à esquerda, "+" à direita; o cabeçalho "@@" separa os trechos.</summary>
    internal static ConteudoDoArquivoDoPatch SoTrechos(byte[] trecho)
    {
        var (antes, depois) = (new StringBuilder(), new StringBuilder());
        var noTrecho = false;
        foreach (var linha in Encoding.Latin1.GetString(trecho).Split('\n'))
        {
            if (linha.StartsWith("diff --git ", StringComparison.Ordinal)) noTrecho = false;
            if (linha.StartsWith("@@", StringComparison.Ordinal))
            {
                noTrecho = true;
                antes.Append(linha).Append('\n');
                depois.Append(linha).Append('\n');
                continue;
            }
            if (!noTrecho || linha.Length == 0) continue;
            var resto = linha[1..] + "\n";
            if (linha[0] is ' ' or '-') antes.Append(resto);
            if (linha[0] is ' ' or '+') depois.Append(resto);
        }
        return new(Encoding.Latin1.GetBytes(antes.ToString()), Encoding.Latin1.GetBytes(depois.ToString()), true);
    }
}

/// <summary>O patch num arquivo em %TEMP% (o git lê dele), apagado no fim.</summary>
internal sealed class ArquivoTemporario : IDisposable
{
    ArquivoTemporario(string caminho) => Caminho = caminho;

    public string Caminho { get; }

    public static ArquivoTemporario Com(byte[] conteudo)
    {
        var caminho = Path.Combine(Path.GetTempPath(), $"gitstation-patch-{Guid.NewGuid():N}.patch");
        File.WriteAllBytes(caminho, conteudo);
        return new(caminho);
    }

    public void Dispose()
    {
        try { File.Delete(Caminho); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class PastaTemporaria : IDisposable
{
    PastaTemporaria(string caminho) => Caminho = caminho;

    public string Caminho { get; }

    public static PastaTemporaria Criar() => new(Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"gitstation-patch-{Guid.NewGuid():N}")).FullName);

    /// <summary>Caminho do arquivo dentro da pasta; nulo se o nome do patch apontar para fora dela.</summary>
    public string? Dentro(string relativo)
    {
        var completo = Path.GetFullPath(Path.Combine(Caminho, relativo.Replace('/', Path.DirectorySeparatorChar)));
        return completo.StartsWith(Caminho + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? completo : null;
    }

    public void Dispose()
    {
        try
        {
            foreach (var arquivo in Directory.EnumerateFiles(Caminho, "*", SearchOption.AllDirectories)) File.SetAttributes(arquivo, FileAttributes.Normal);
            Directory.Delete(Caminho, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
