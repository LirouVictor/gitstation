using System.Runtime.InteropServices;
using System.Text;

namespace GitStation.Core.Diff;

internal enum TipoTrechoSvn { Igual, Entrando, Atual, Ambos, Conflito }

internal readonly record struct TrechoSvn(TipoTrechoSvn Tipo, int BaseInicio, int BaseTotal,
    int EntrandoInicio, int EntrandoTotal, int AtualInicio, int AtualTotal);

internal static class LibSvnDiff
{
    static readonly Lazy<bool> Disponivel = new(Inicializar);

    internal static IReadOnlyList<TrechoSvn>? Comparar(ArquivoTexto origem, ArquivoTexto entrando, ArquivoTexto atual)
        => Executar<TrechoSvn>((pool, opcoes, saida) =>
        {
            var erro = Nativo.Comparar(out var diff, TextoNativo(origem, pool), TextoNativo(entrando, pool), TextoNativo(atual, pool), opcoes, pool);
            if (erro != 0) return erro;
            var tabela = new Nativo.Saida(
                Registrar(TipoTrechoSvn.Igual, saida), Registrar(TipoTrechoSvn.Entrando, saida),
                Registrar(TipoTrechoSvn.Atual, saida), Registrar(TipoTrechoSvn.Ambos, saida),
                (_, b, nb, e, ne, a, na, _) => Adicionar(saida, TipoTrechoSvn.Conflito, b, nb, e, ne, a, na));
            return Nativo.Ler(diff, 0, ref tabela, 0, 0);
        });

    internal static IReadOnlyList<Bloco>? CompararLinhas(IReadOnlyList<string> esquerda, IReadOnlyList<string> direita, bool ignorarEspacos)
    {
        // A lib trata CR como fim de linha, inclusive quando está no meio do texto de uma linha.
        if (esquerda.Any(TemQuebra) || direita.Any(TemQuebra)) return null;
        return Executar<Bloco>((pool, opcoes, resultado) =>
        {
            var erro = Nativo.CompararDois(out var diff, TextoDasLinhas(esquerda, ignorarEspacos, pool),
                TextoDasLinhas(direita, ignorarEspacos, pool), opcoes, pool);
            if (erro != 0) return erro;
            var tabela = new Nativo.Saida(null, (_, e, ne, d, nd, _, _) =>
            {
                resultado.Add(new((int)e, (int)ne, (int)d, (int)nd));
                return 0;
            }, null, null, null);
            return Nativo.Ler(diff, 0, ref tabela, 0, 0);
        });
    }

    static bool TemQuebra(string linha) => linha.Contains('\r') || linha.Contains('\n');

    static nint TextoDasLinhas(IReadOnlyList<string> linhas, bool ignorarEspacos, nint pool)
    {
        if (linhas.Count == 0) return CopiarTexto("", pool);
        var texto = ignorarEspacos ? linhas.Select(l => l.Trim()) : linhas;
        return CopiarTexto(string.Join('\n', texto) + '\n', pool);
    }

    static List<T>? Executar<T>(Func<nint, nint, List<T>, nint> calcular)
    {
        if (!Disponivel.Value || Nativo.CriarPool(out var pool, 0, 0, 0) != 0) return null;
        try
        {
            var resultado = new List<T>();
            var erro = calcular(pool, Nativo.CriarOpcoes(pool), resultado);
            if (erro == 0) return resultado;
            Nativo.LimparErro(erro);
            return null;
        }
        catch (DllNotFoundException) { return null; }
        catch (BadImageFormatException) { return null; }
        catch (EntryPointNotFoundException) { return null; }
        finally { Nativo.DestruirPool(pool); }
    }

    static bool Inicializar()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64) return false;
        try { return Nativo.Inicializar() == 0; }
        catch (EntryPointNotFoundException) { return false; }
        catch (DllNotFoundException) { return false; }
        catch (BadImageFormatException) { return false; }
    }

    static nint TextoNativo(ArquivoTexto texto, nint pool)
    {
        var resultado = new StringBuilder();
        for (var i = 0; i < texto.Linhas.Count; i++)
        {
            resultado.Append(texto.Linhas[i]);
            if (texto.Fins[i] == FimDeLinha.CrLf) resultado.Append('\r');
            if (texto.Fins[i] != FimDeLinha.Nenhum) resultado.Append('\n');
        }
        return CopiarTexto(resultado.ToString(), pool);
    }

    static nint CopiarTexto(string texto, nint pool)
    {
        var bytes = Encoding.UTF8.GetBytes(texto);
        return Nativo.CopiarTexto(bytes, (nuint)bytes.Length, pool);
    }

    static Nativo.AoTrecho Registrar(TipoTrechoSvn tipo, List<TrechoSvn> resultado) =>
        (_, b, nb, e, ne, a, na) => Adicionar(resultado, tipo, b, nb, e, ne, a, na);

    static nint Adicionar(List<TrechoSvn> resultado, TipoTrechoSvn tipo, long b, long nb, long e, long ne, long a, long na)
    {
        resultado.Add(new(tipo, (int)b, (int)nb, (int)e, (int)ne, (int)a, (int)na));
        return 0;
    }

    static class Nativo
    {
        const string Apr = "libapr-1.dll";
        const string Subr = "libsvn_subr-1.dll";
        const string Diff = "libsvn_diff-1.dll";
        const DllImportSearchPath Diretorios = DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.UseDllDirectoryForDependencies;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate nint AoTrecho(nint estado, long b, long nb, long e, long ne, long a, long na);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate nint AoConflito(nint estado, long b, long nb, long e, long ne, long a, long na, nint detalhes);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Saida(AoTrecho? igual, AoTrecho? entrando, AoTrecho? atual, AoTrecho? ambos, AoConflito? conflito)
        {
            public AoTrecho? Igual = igual;
            public AoTrecho? Entrando = entrando;
            public AoTrecho? Atual = atual;
            public AoTrecho? Ambos = ambos;
            public AoConflito? Conflito = conflito;
        }

        // Os callbacks são marshaled como ponteiros de função da tabela pública svn_diff_output_fns_t.
#pragma warning disable SYSLIB1054
        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Apr, EntryPoint = "apr_initialize", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Inicializar();

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Apr, EntryPoint = "apr_pool_create_ex", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int CriarPool(out nint pool, nint pai, nint abortar, nint alocador);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Apr, EntryPoint = "apr_pool_destroy", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void DestruirPool(nint pool);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Subr, EntryPoint = "svn_string_ncreate", CallingConvention = CallingConvention.Cdecl)]
        internal static extern nint CopiarTexto(byte[] bytes, nuint tamanho, nint pool);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Subr, EntryPoint = "svn_error_clear", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void LimparErro(nint erro);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Diff, EntryPoint = "svn_diff_file_options_create", CallingConvention = CallingConvention.Cdecl)]
        internal static extern nint CriarOpcoes(nint pool);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Diff, EntryPoint = "svn_diff_mem_string_diff", CallingConvention = CallingConvention.Cdecl)]
        internal static extern nint CompararDois(out nint diff, nint esquerda, nint direita, nint opcoes, nint pool);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Diff, EntryPoint = "svn_diff_mem_string_diff3", CallingConvention = CallingConvention.Cdecl)]
        internal static extern nint Comparar(out nint diff, nint origem, nint entrando, nint atual, nint opcoes, nint pool);

        [DefaultDllImportSearchPaths(Diretorios)]
        [DllImport(Diff, EntryPoint = "svn_diff_output2", CallingConvention = CallingConvention.Cdecl)]
        internal static extern nint Ler(nint diff, nint estado, ref Saida saida, nint cancelar, nint estadoCancelamento);
#pragma warning restore SYSLIB1054
    }
}
