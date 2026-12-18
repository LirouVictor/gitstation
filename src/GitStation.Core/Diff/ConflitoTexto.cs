using System.Text.RegularExpressions;
using GitStation.Core.Localizacao;

namespace GitStation.Core.Diff;

/// <summary>O que fica no lugar do conflito.</summary>
public enum EscolhaConflito { Entrando = 1, Atual = 2, AtualDepoisEntrando = 3, EntrandoDepoisAtual = 4 }

/// <summary>Um trecho que o git não juntou sozinho, com o que cada lado tem nele.</summary>
public sealed record ConflitoTexto(int Numero, IReadOnlyList<string> Atual, IReadOnlyList<string> Base, IReadOnlyList<string> Entrando)
{
    public IReadOnlyList<string> Linhas(EscolhaConflito escolha) => escolha switch
    {
        EscolhaConflito.Entrando => Entrando,
        EscolhaConflito.Atual => Atual,
        EscolhaConflito.AtualDepoisEntrando => [.. Atual, .. Entrando],
        _ => [.. Entrando, .. Atual],
    };
}

/// <summary>
/// Texto da pasta de trabalho: cada bloco completo de conflito vira uma linha de aviso no editor.
/// A linha de aviso é a fonte da verdade do que está pendente: desfazer, refazer e editar o resultado continuam
/// certos sem nenhum estado à parte.
/// </summary>
public sealed partial class JuncaoConflito
{
    public const int TamanhoDoMarcador = 7;

    JuncaoConflito(IReadOnlyList<string> resultado, IReadOnlyList<ConflitoTexto> conflitos, int tamanhoDoMarcador, IReadOnlyList<int> posicoes)
        => (Resultado, Conflitos, _tamanhoDoMarcador, Posicoes) = (resultado, conflitos, tamanhoDoMarcador, posicoes);

    readonly int _tamanhoDoMarcador;
    public IReadOnlyList<string> Resultado { get; }

    public IReadOnlyList<ConflitoTexto> Conflitos { get; }
    IReadOnlyList<int> Posicoes { get; }
    internal bool TemJuncaoAutomatica { get; private init; }

    internal readonly record struct LinhaDaJuncao(string Texto, ConflitoTexto? Conflito = null);

    internal JuncaoConflito AplicarJuncoes(IReadOnlyDictionary<int, IReadOnlyList<LinhaDaJuncao>> juncoes)
    {
        if (juncoes.Count == 0) return this;
        var conflitos = new List<ConflitoTexto>();
        var posicoes = new List<int>();
        var resultado = new List<string>();
        var inicio = 0;
        foreach (var conflito in Conflitos)
        {
            var posicao = Posicoes[conflito.Numero - 1];
            resultado.AddRange(Resultado.Skip(inicio).Take(posicao - inicio));
            if (!juncoes.TryGetValue(conflito.Numero, out var linhas)) linhas = [new("", conflito)];
            foreach (var linha in linhas)
            {
                if (linha.Conflito is { } pendente)
                {
                    posicoes.Add(resultado.Count);
                    conflitos.Add(pendente with { Numero = conflitos.Count + 1 });
                }
                resultado.Add(linha.Texto);
            }
            inicio = posicao + 1;
        }
        resultado.AddRange(Resultado.Skip(inicio));
        for (var i = 0; i < posicoes.Count; i++) resultado[posicoes[i]] = TextoDaMarca(i + 1, conflitos.Count);
        return new(resultado, conflitos, _tamanhoDoMarcador, posicoes) { TemJuncaoAutomatica = true };
    }

    /// <summary>
    /// No idioma da interface. A marca de outro idioma continua valendo (<see cref="Pendentes"/> e o <c>conflito.js</c> leem as duas):
    /// um resultado aberto em português e salvo depois em inglês não perde os conflitos pendentes.
    /// </summary>
    public static string TextoDaMarca(int numero, int total) => Mensagens.Formatar("ConflitoMarca", numero, total);

    /// <summary>Linhas que ainda são aviso de conflito: número do conflito → linha (base 0).</summary>
    public static Dictionary<int, int> Pendentes(IReadOnlyList<string> linhas)
    {
        var pendentes = new Dictionary<int, int>();
        for (var i = 0; i < linhas.Count; i++)
        {
            if (!linhas[i].Contains('⚠')) continue;
            var marca = Marca().Match(linhas[i]);
            if (marca.Success) pendentes[int.Parse(marca.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture)] = i;
        }
        return pendentes;
    }

    public static JuncaoConflito Ler(IReadOnlyList<string> linhas, int tamanhoDoMarcador = TamanhoDoMarcador)
    {
        var resultado = new List<string>();
        var conflitos = new List<ConflitoTexto>();
        var posicoes = new List<int>();
        for (var i = 0; i < linhas.Count; i++)
        {
            if (Marcador(linhas[i], tamanhoDoMarcador) != '<' ||
                !LerBloco(linhas, i, tamanhoDoMarcador, conflitos.Count + 1, out var bloco, out var fim))
            {
                resultado.Add(linhas[i]);
                continue;
            }

            conflitos.Add(bloco);
            posicoes.Add(resultado.Count);
            resultado.Add("");
            i = fim;
        }
        for (var i = 0; i < conflitos.Count; i++) resultado[posicoes[i]] = TextoDaMarca(i + 1, conflitos.Count);
        return new(resultado, conflitos, tamanhoDoMarcador, posicoes);
    }

    internal bool TemMarcadoresGit(IReadOnlyList<string> linhas) =>
        linhas.Any(linha => Marcador(linha, _tamanhoDoMarcador) is '<' or '|' or '>');

    static bool LerBloco(IReadOnlyList<string> linhas, int inicio, int tamanho, int numero, out ConflitoTexto bloco, out int fim)
    {
        bloco = null!;
        fim = -1;
        var (primeira, tipo) = BuscarMarcador(linhas, inicio + 1, tamanho);
        var (separador, tipoSeparador) = tipo == '|' ? BuscarMarcador(linhas, primeira + 1, tamanho) : (primeira, tipo);
        if (tipoSeparador != '=') return false;
        var (fechamento, tipoFechamento) = BuscarMarcador(linhas, separador + 1, tamanho);
        if (tipoFechamento != '>') return false;

        IReadOnlyList<string> Trecho(int de, int ate) => Enumerable.Range(de, ate - de).Select(i => linhas[i]).ToArray();
        bloco = new(numero, Trecho(inicio + 1, primeira), tipo == '|' ? Trecho(primeira + 1, separador) : [], Trecho(separador + 1, fechamento));
        fim = fechamento;
        return true;
    }

    static (int Linha, char Tipo) BuscarMarcador(IReadOnlyList<string> linhas, int inicio, int tamanho)
    {
        for (var i = inicio; i < linhas.Count; i++)
        {
            var tipo = Marcador(linhas[i], tamanho);
            if (tipo != '\0') return (i, tipo);
        }
        return (-1, '\0');
    }

    static char Marcador(string linha, int tamanho)
    {
        if (tamanho <= 0 || linha.Length < tamanho) return '\0';
        var tipo = linha[0];
        if (tipo is not ('<' or '|' or '=' or '>') || (linha.Length > tamanho && (tipo == '=' || linha[tamanho] != ' '))) return '\0';
        return linha.AsSpan(0, tamanho).IndexOfAnyExcept(tipo) < 0 ? tipo : '\0';
    }

    // Mesma expressão do MARCA do Monaco/conflito.js: mudou uma, mude a outra.
    [GeneratedRegex(@"^\s*⚠  (?:Conflito|Conflict) (\d+) (?:de|of) \d+")]
    private static partial Regex Marca();
}
