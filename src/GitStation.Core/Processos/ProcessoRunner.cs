using System.ComponentModel;
using System.Diagnostics;

namespace GitStation.Core.Processos;

public sealed class ProcessoRunner : IProcessoRunner
{
    public async Task<SaidaProcesso> ExecutarAsync(ComandoProcesso comando, CancellationToken cancelar = default)
    {
        using var processo = new Process { StartInfo = Montar(comando) };
        var relogio = Stopwatch.StartNew();
        try
        {
            processo.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or DirectoryNotFoundException)
        {
            return SaidaProcesso.NaoIniciou(Mensagens.Formatar("ProcessoNaoIniciouArquivo", comando.Arquivo, ex.Message));
        }

        var saida = LerTudoAsync(processo.StandardOutput.BaseStream);
        var erro = LerTudoAsync(processo.StandardError.BaseStream);
        if (comando.EntradaDepoisDe is null) await EscreverEntradaAsync(processo, comando.Entrada);

        using var limite = new CancellationTokenSource();
        if (comando.Timeout is { } t) limite.CancelAfter(t);
        using var junto = CancellationTokenSource.CreateLinkedTokenSource(cancelar, limite.Token);
        // Encerra já no Cancel(), não na continuação do await (que pode estar na fila de um dispatcher que não roda mais): o processo
        // tem a pasta do projeto como pasta de trabalho e a mantém em uso, e quem cancela (o app fechando) espera a pasta livre.
        using var aoCancelar = cancelar.Register(() => Encerrar(processo, esperar: true));
        try
        {
            if (comando.EntradaDepoisDe is { } antes)
            {
                await antes.WaitAsync(junto.Token);
                await EscreverEntradaAsync(processo, comando.Entrada);
            }
            await processo.WaitForExitAsync(junto.Token);
        }
        catch (OperationCanceledException) when (junto.IsCancellationRequested)
        {
            Encerrar(processo);
            await processo.WaitForExitAsync(CancellationToken.None);
        }
        catch
        {
            Encerrar(processo, esperar: true);
            throw;
        }

        var cancelado = cancelar.IsCancellationRequested;
        var expirou = !cancelado && limite.IsCancellationRequested;
        var (texto, textoErro) = await LerSaidasAsync(saida, erro, interrompido: cancelado || expirou);
        return new SaidaProcesso(processo.ExitCode, texto, textoErro, relogio.Elapsed, expirou, cancelado);
    }

    // Encerrado à força, um processo neto que escapou do Kill (o sh/sleep de um hook do servidor, por exemplo) pode
    // manter o pipe aberto e a leitura só acabaria quando ele terminasse: Cancelar ficaria preso. Espera um pouco e desiste.
    static async Task<(byte[] Texto, byte[] Erro)> LerSaidasAsync(Task<byte[]> saida, Task<byte[]> erro, bool interrompido)
    {
        var ambas = Task.WhenAll(saida, erro);
        if (!interrompido)
        {
            await ambas;
            return (saida.Result, erro.Result);
        }

        try
        {
            await ambas.WaitAsync(TimeSpan.FromSeconds(2));
            return (saida.Result, erro.Result);
        }
        catch (TimeoutException)
        {
            return ([], []);
        }
    }

    static ProcessStartInfo Montar(ComandoProcesso c)
    {
        var info = new ProcessStartInfo(c.Arquivo)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = c.Entrada is not null,
            WorkingDirectory = c.PastaDeTrabalho ?? string.Empty,
        };
        foreach (var argumento in c.Argumentos) info.ArgumentList.Add(argumento);
        foreach (var (chave, valor) in c.Ambiente ?? new Dictionary<string, string?>())
        {
            if (valor is null) info.Environment.Remove(chave);
            else info.Environment[chave] = valor;
        }

        return info;
    }

    static async Task EscreverEntradaAsync(Process processo, byte[]? entrada)
    {
        if (entrada is null) return;
        try
        {
            await processo.StandardInput.BaseStream.WriteAsync(entrada);
            processo.StandardInput.Close();
        }
        catch (IOException)
        {
            // o processo pode fechar a entrada antes de ler tudo; o código de saída diz o resto
        }
    }

    static void Encerrar(Process processo, bool esperar = false)
    {
        try
        {
            processo.Kill(entireProcessTree: true);
            // O Kill só pede o fim; a pasta de trabalho é solta quando o processo termina de fato.
            if (esperar) processo.WaitForExit(2000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* já terminou ou está terminando */ }
    }

    static async Task<byte[]> LerTudoAsync(Stream fluxo)
    {
        using var memoria = new MemoryStream();
        try
        {
            await fluxo.CopyToAsync(memoria);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // leitura abandonada (LerSaidasAsync) e o processo já descartado
        }
        return memoria.ToArray();
    }
}
