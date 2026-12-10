using System.Text.Json;
using System.Text.Json.Serialization;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Monaco;

[JsonConverter(typeof(TextoMonaco.Conversor))]
internal readonly record struct TextoMonaco(ArquivoTexto? Arquivo)
{
    public sealed class Conversor : JsonConverter<TextoMonaco>
    {
        const int TamanhoDoTrecho = 8 * 1024;

        public override TextoMonaco Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new(ArquivoTexto.DeTexto(reader.GetString() ?? ""));

        public override void Write(Utf8JsonWriter writer, TextoMonaco value, JsonSerializerOptions options)
        {
            if (value.Arquivo is not { } arquivo || arquivo.Linhas.Count == 0)
            {
                writer.WriteStringValue("");
                return;
            }

            Span<char> buffer = stackalloc char[TamanhoDoTrecho];
            var usados = 0;
            for (var i = 0; i < arquivo.Linhas.Count; i++)
            {
                Acrescentar(writer, buffer, ref usados, arquivo.Linhas[i]);
                Acrescentar(writer, buffer, ref usados, arquivo.Fins[i] switch
                {
                    FimDeLinha.CrLf => "\r\n",
                    FimDeLinha.Lf => "\n",
                    _ => "",
                });
            }
            writer.WriteStringValueSegment(buffer[..usados], isFinalSegment: true);
        }

        static void Acrescentar(Utf8JsonWriter writer, Span<char> buffer, ref int usados, ReadOnlySpan<char> texto)
        {
            while (!texto.IsEmpty)
            {
                if (usados == buffer.Length)
                {
                    // Deixe o início de um par UTF-16 para o próximo trecho.
                    var excedente = char.IsHighSurrogate(buffer[^1]) ? 1 : 0;
                    writer.WriteStringValueSegment(buffer[..(usados - excedente)], isFinalSegment: false);
                    if (excedente != 0) buffer[0] = buffer[^1];
                    usados = excedente;
                }
                var quantidade = Math.Min(texto.Length, buffer.Length - usados);
                texto[..quantidade].CopyTo(buffer[usados..]);
                usados += quantidade;
                texto = texto[quantidade..];
            }
        }
    }
}
