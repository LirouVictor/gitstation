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

public sealed class AcoesEmArquivosLocais(ServicoDiff diff)
{
    internal static bool PodeAlterar(ArquivoAlterado arquivo, bool excluir) =>
        excluir ? arquivo.Tipo == TipoAlteracao.Novo : arquivo.Tipo is not (TipoAlteracao.Novo or TipoAlteracao.EmConflito);

    public Task<bool> ExecutarAsync(IReadOnlyList<AlvoDeArquivoLocal> alvos, bool excluir, IServicoDeDialogos dialogos) =>
        ExecutarAsync(alvos, excluir, dialogos, MoverParaLixeira);

    internal async Task<bool> ExecutarAsync(IReadOnlyList<AlvoDeArquivoLocal> alvos, bool excluir,
        IServicoDeDialogos dialogos, Action<IReadOnlyList<string>> moverParaLixeira)
    {
        var escolhidos = alvos.Where(a => PodeAlterar(a.Arquivo, excluir)).Distinct().ToArray();
        if (escolhidos.Length == 0) return false;
        var titulo = excluir ? Textos.Ler("DiffConfirmarExcluir") : Textos.Ler("DiffConfirmarDescartar");
        var efeito = excluir
            ? Textos.Ler("DiffExplicarExcluir")
            : Textos.Ler("DiffExplicarDescartar");
        var amostra = escolhidos.Take(12).Select(a => a.Texto);
        var demais = escolhidos.Length > 12 ? "\n" + Textos.Formatar("DiffArquivosDemais", escolhidos.Length - 12) : "";
        if (!await dialogos.ConfirmarAsync(new Previa(titulo, $"{efeito}\n\n{string.Join("\n", amostra)}{demais}", []) { Destrutiva = true })) return false;

        // Um status por repositório e uma única ida à Lixeira: arquivo por arquivo, 200 arquivos levavam minutos.
        var falhas = new List<string>();
        var paraLixeira = new List<string>();
        foreach (var grupo in escolhidos.GroupBy(a => a.Repositorio, StringComparer.OrdinalIgnoreCase))
        {
            var itens = grupo.ToArray();
            var arquivos = itens.Select(a => a.Arquivo).ToArray();
            if (!excluir)
            {
                var descartes = await diff.DescartarAsync(grupo.Key, arquivos);
                for (var i = 0; i < itens.Length; i++)
                    if (!descartes[i].EhOk) falhas.Add($"{itens[i].Texto}: {descartes[i].Erro}");
                continue;
            }

            var caminhos = await diff.LocalizarArquivosNovosAsync(grupo.Key, arquivos);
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
