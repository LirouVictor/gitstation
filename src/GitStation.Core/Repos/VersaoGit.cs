namespace GitStation.Core.Repos;

/// <summary>Leitura e comparação da versão do Git instalado, num só lugar.</summary>
/// <param name="Linha">Primeira linha de <c>git --version</c>; vazia se o Git não respondeu.</param>
public sealed record VersaoGit(string Linha)
{
    const string Prefixo = "git version ";

    /// <summary>A maior exigência do app: <c>cherry-pick --empty=drop</c> chegou no Git 2.45.</summary>
    public static readonly Version Minima = new(2, 45);

    /// <summary>Como aparece no rodapé e nas Configurações.</summary>
    public string Exibicao => Linha.Length == 0
        ? Mensagens.Ler("AmbienteGitNaoEncontrado")
        : Linha.Replace(Prefixo, "git ", StringComparison.OrdinalIgnoreCase);

    /// <summary>Versão completa, sem o prefixo (ex.: <c>2.45.0.windows.1</c>).</summary>
    public string Texto => Linha.StartsWith(Prefixo, StringComparison.OrdinalIgnoreCase) ? Linha[Prefixo.Length..] : Linha;

    /// <summary>Só maior e menor: nenhuma opção depende da correção nem do <c>.windows.N</c>. Nulo se não deu para ler.</summary>
    public Version? Numero => Linha.StartsWith(Prefixo, StringComparison.OrdinalIgnoreCase)
        && Version.TryParse(string.Join('.', Texto.Split('.').Take(2)), out var numero) ? numero : null;

    /// <summary>Versão ilegível ou Git ausente não contam como abaixo: não dá para afirmar.</summary>
    public bool AbaixoDaMinima => Numero is { } numero && numero < Minima;

    /// <summary>Por que o cherry-pick não pode começar com este Git; nulo se pode. Confira antes de mudar a fila ou o repositório.</summary>
    public Erro? ErroDoCherryPick => AbaixoDaMinima
        ? new Erro(Mensagens.Formatar("CherryPickGitAntigo", Minima, Texto), AcaoSugerida: Mensagens.Ler("CherryPickAtualizeGit"))
        : null;

    /// <summary>Lê na pasta do app: a de um projeto pode não existir mais.</summary>
    public static Task<VersaoGit> LerAsync(IGit git, CancellationToken cancelar = default) => LerAsync(git, Environment.CurrentDirectory, cancelar);

    public static async Task<VersaoGit> LerAsync(IGit git, string pasta, CancellationToken cancelar = default)
    {
        var saida = await git.ExecutarBrutoAsync(Git.Em(pasta).Opcao("--version"), cancelar);
        return new(saida.Sucesso ? saida.PrimeiraLinha() : "");
    }
}
