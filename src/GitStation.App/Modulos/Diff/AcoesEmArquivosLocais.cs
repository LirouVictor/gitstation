using GitStation.App.Localizacao;
using System.IO;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using System.Runtime.InteropServices;

namespace GitStation.App.Modulos.Diff;

public sealed record AlvoDeArquivoLocal(string Repositorio, ArquivoAlterado Arquivo)
{
    public string Texto => $"{Path.GetFileName(Repositorio)} · {Arquivo.Caminho} · {Arquivo.Descricao}";
}

/// <summary>
/// "Descartar…" dos arquivos marcados: o que é rastreado volta ao último commit (git) e o arquivo novo vai para a Lixeira.
/// Uma confirmação só, com as duas listas separadas.
/// </summary>
public sealed class AcoesEmArquivosLocais(ServicoDiff diff)
{
    const int Amostra = 12;

    /// <summary>Conflito se resolve na tela de conflito, não aqui.</summary>
    internal static bool PodeDescartar(ArquivoAlterado arquivo) => arquivo.Tipo != TipoAlteracao.EmConflito;

    internal static bool EhNovo(ArquivoAlterado arquivo) => arquivo.Tipo == TipoAlteracao.Novo;

    public Task<bool> ExecutarAsync(IReadOnlyList<AlvoDeArquivoLocal> alvos, IServicoDeDialogos dialogos) =>
        ExecutarAsync(alvos, dialogos, MoverParaLixeira);

    internal async Task<bool> ExecutarAsync(IReadOnlyList<AlvoDeArquivoLocal> alvos, IServicoDeDialogos dialogos,
        Action<IReadOnlyList<string>> moverParaLixeira)
    {
        var escolhidos = alvos.Where(a => PodeDescartar(a.Arquivo)).Distinct().ToArray();
        if (escolhidos.Length == 0) return false;
        var (novos, rastreados) = (escolhidos.Where(a => EhNovo(a.Arquivo)).ToArray(), escolhidos.Where(a => !EhNovo(a.Arquivo)).ToArray());
        if (!await dialogos.ConfirmarAsync(new Previa(Textos.Ler("DiffConfirmarDescarte"), Explicar(rastreados, novos), []) { Destrutiva = true })) return false;

        // Um status por repositório e uma única ida à Lixeira: arquivo por arquivo, 200 arquivos levavam minutos.
        var falhas = new List<string>();
        foreach (var grupo in rastreados.GroupBy(a => a.Repositorio, StringComparer.OrdinalIgnoreCase))
        {
            var itens = grupo.ToArray();
            var descartes = await diff.DescartarAsync(grupo.Key, [.. itens.Select(a => a.Arquivo)]);
            for (var i = 0; i < itens.Length; i++)
                if (!descartes[i].EhOk) falhas.Add($"{itens[i].Texto}: {descartes[i].Erro}");
        }

        var paraLixeira = new List<string>();
        foreach (var grupo in novos.GroupBy(a => a.Repositorio, StringComparer.OrdinalIgnoreCase))
        {
            var itens = grupo.ToArray();
            var caminhos = await diff.LocalizarArquivosNovosAsync(grupo.Key, [.. itens.Select(a => a.Arquivo)]);
            for (var i = 0; i < itens.Length; i++)
                if (caminhos[i].EhOk) paraLixeira.Add(caminhos[i].Valor);
                else falhas.Add($"{itens[i].Texto}: {caminhos[i].Erro}");
        }

        if (paraLixeira.Count > 0)
        {
            try
            {
                await Task.Run(() => moverParaLixeira(paraLixeira));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                falhas.Add(ex.Message);
            }
        }

        if (falhas.Count > 0)
            await dialogos.InformarAsync(Textos.Ler("DiffArquivosNaoAlterados"), string.Join("\n", falhas));
        return true;
    }

    /// <summary>O que acontece com cada grupo, cada um com a sua lista; o grupo vazio não aparece.</summary>
    internal static string Explicar(IReadOnlyList<AlvoDeArquivoLocal> rastreados, IReadOnlyList<AlvoDeArquivoLocal> novos)
    {
        static string Lista(IReadOnlyList<AlvoDeArquivoLocal> alvos) =>
            string.Join("\n", alvos.Take(Amostra).Select(a => a.Texto))
            + (alvos.Count > Amostra ? "\n" + Textos.Formatar("DiffArquivosDemais", alvos.Count - Amostra) : "");
        var partes = new List<string>();
        if (rastreados.Count > 0)
            partes.Add(Textos.Formatar("DiffDescarteRestaura", Core.Plural.De(rastreados.Count, "Arquivos")) + "\n" + Lista(rastreados));
        if (novos.Count > 0)
            partes.Add(Textos.Formatar("DiffDescarteLixeira", Core.Plural.De(novos.Count, "Arquivos")) + "\n" + Lista(novos));
        return string.Join("\n\n", partes);
    }

    // SHFileOperation aceita vários caminhos de uma vez (separados por \0, a lista termina com \0\0): o Windows
    // mostra um único progresso e a Lixeira recebe tudo numa operação, como no Explorer e no TortoiseGit.
    static void MoverParaLixeira(IReadOnlyList<string> caminhos)
    {
        var operacao = new OperacaoDeArquivos
        {
            Funcao = ExcluirArquivos,
            Origem = string.Join('\0', caminhos) + "\0\0",
            Opcoes = PermitirDesfazer | SemConfirmacao | AvisarSeExcluirDeVez,
        };
        var codigo = SHFileOperation(ref operacao);
        if (operacao.Abortada) throw new OperationCanceledException();
        if (codigo != 0)
            throw new IOException(Textos.Formatar("DiffLixeiraFalhou", $"0x{codigo:X}"));
    }

    const uint ExcluirArquivos = 3;
    const ushort SemConfirmacao = 0x10;
    const ushort PermitirDesfazer = 0x40;
    const ushort AvisarSeExcluirDeVez = 0x4000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OperacaoDeArquivos
    {
        public IntPtr Janela;
        public uint Funcao;
        public string Origem;
        public string? Destino;
        public ushort Opcoes;
        [MarshalAs(UnmanagedType.Bool)] public bool Abortada;
        public IntPtr Mapeamentos;
        public string? Titulo;
    }

    [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int SHFileOperation(ref OperacaoDeArquivos operacao);
}
