using GitStation.App.Localizacao;
using System.IO;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using Microsoft.VisualBasic.FileIO;

namespace GitStation.App.Modulos.Diff;

public sealed record AlvoDeArquivoLocal(string Repositorio, ArquivoAlterado Arquivo)
{
    public string Texto => $"{Path.GetFileName(Repositorio)} · {Arquivo.Caminho} · {Arquivo.Descricao}";
}

public sealed class AcoesEmArquivosLocais(ServicoDiff diff)
{
    internal static bool PodeAlterar(ArquivoAlterado arquivo, bool excluir) =>
        excluir ? arquivo.Tipo == TipoAlteracao.Novo : arquivo.Tipo is not (TipoAlteracao.Novo or TipoAlteracao.EmConflito);

    public Task<bool> ExecutarAsync(IReadOnlyList<AlvoDeArquivoLocal> alvos, bool excluir, IServicoDeDialogos dialogos) =>
        ExecutarAsync(alvos, excluir, dialogos, MoverParaLixeira);

    internal async Task<bool> ExecutarAsync(IReadOnlyList<AlvoDeArquivoLocal> alvos, bool excluir,
        IServicoDeDialogos dialogos, Action<string> moverParaLixeira)
    {
        var escolhidos = alvos.Where(a => PodeAlterar(a.Arquivo, excluir)).Distinct().ToArray();
        if (escolhidos.Length == 0) return false;
        var titulo = excluir ? Textos.Ler("DiffConfirmarExcluir") : Textos.Ler("DiffConfirmarDescartar");
        var efeito = excluir
            ? Textos.Ler("DiffExplicarExcluir")
            : Textos.Ler("DiffExplicarDescartar");
        var amostra = escolhidos.Take(12).Select(a => a.Texto);
        var demais = escolhidos.Length > 12 ? "\n" + Textos.Formatar("DiffArquivosDemais", escolhidos.Length - 12) : "";
        if (!await dialogos.ConfirmarAsync(new Previa(titulo, $"{efeito}\n\n{string.Join("\n", amostra)}{demais}", []))) return false;

        var falhas = new List<string>();
        foreach (var alvo in escolhidos)
        {
            if (!excluir)
            {
                var resultado = await diff.DescartarAsync(alvo.Repositorio, alvo.Arquivo);
                if (!resultado.EhOk) falhas.Add($"{alvo.Texto}: {resultado.Erro}");
                continue;
            }

            var caminho = await diff.LocalizarArquivoNovoAsync(alvo.Repositorio, alvo.Arquivo);
            if (!caminho.EhOk)
            {
                falhas.Add($"{alvo.Texto}: {caminho.Erro}");
                continue;
            }
            try
            {
                await Task.Run(() => moverParaLixeira(caminho.Valor));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                falhas.Add($"{alvo.Texto}: {ex.Message}");
            }
        }

        if (falhas.Count > 0)
            await dialogos.InformarAsync(Textos.Ler("DiffArquivosNaoAlterados"), string.Join("\n", falhas));
        return true;
    }

    static void MoverParaLixeira(string caminho) => FileSystem.DeleteFile(caminho, UIOption.AllDialogs,
        RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
}
