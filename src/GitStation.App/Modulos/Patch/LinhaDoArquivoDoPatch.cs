using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Operacoes.Patch;

namespace GitStation.App.Modulos.Patch;

/// <summary>Linha da lista de arquivos do patch: nome, pasta, +/− e a etiqueta de encaixe no tom da coluna Situação.</summary>
public sealed record LinhaDoArquivoDoPatch(ArquivoDoPatch Arquivo)
{
    public string Pasta => Arquivo.Antigo is { } antigo ? Textos.Formatar("PatchRenomeadoDe", antigo) : Arquivo.Pasta;

    public string Local => Arquivo.AlteradoLocalmente ? (Pasta.Length > 0 ? " · " : "") + Textos.Ler("PatchAlteradoLocalmente") : "";

    public string Adicoes => Arquivo.Adicoes is { } n ? $"+{n}" : "";

    public string Remocoes => Arquivo.Remocoes is { } n ? $"−{n}" : Arquivo.Binario ? Textos.Ler("PatchBinario") : "";

    public EtiquetaVisual Etiqueta => Arquivo.Encaixe switch
    {
        EncaixeDoArquivo.Encaixa => new(Textos.Ler(Arquivo.Novo ? "PatchEtiquetaNovo" : Arquivo.Excluido ? "PatchEtiquetaExcluido" : "PatchEtiquetaEncaixa"), TomDeCor.Verde),
        EncaixeDoArquivo.TresVias => new(Textos.Ler("PatchEtiquetaTresVias"), TomDeCor.Amarelo),
        EncaixeDoArquivo.Conflito => new(Textos.Ler("PatchEtiquetaConflito"), TomDeCor.Vermelho),
        _ => new(Textos.Ler("PatchEtiquetaNaoEncaixa"), TomDeCor.Vermelho),
    };

    public string Dica => Arquivo.Caminho;

    public string NomeAcessivel => $"{Arquivo.Caminho}: {Etiqueta.Texto}";
}
