namespace GitStation.Core.Repos;

/// <summary>Transforma a saída de erro do git em causa, explicação e ação sugerida.</summary>
public static class GitErros
{
    /// <param name="hostPadrao">Servidor do origin, para as mensagens que não dizem o host.</param>
    public static Erro Classificar(GitArgs args, SaidaProcesso saida, string hostPadrao = "")
    {
        var comando = args.Argumentos.FirstOrDefault(a => !a.StartsWith('-') && !a.Contains('=')) ?? "git";
        if (saida.FalhaAoIniciar is not null)
            return new Erro(Mensagens.Ler("GitIndisponivel"), saida.FalhaAoIniciar, Mensagens.Ler("GitInstale"));
        if (saida.Cancelado) return Erro.Cancelado;
        if (saida.Expirou) return new Erro(Mensagens.Formatar("GitDemorou", comando), Mensagens.Ler("GitTempoAtingido"), Mensagens.Ler("GitTenteDeNovoRede"));

        var erro = FalhasDoGit.DecodificarOctal(saida.TextoErro);
        return Conhecido(erro + "\n" + saida.Texto, hostPadrao) ?? new Erro(Mensagens.Formatar("GitFalhou", comando, saida.CodigoDeSaida), Detalhe(erro));
    }

    static string? Detalhe(string erro) => erro.Trim() is { Length: > 0 } detalhe ? detalhe : null;

    // A ordem importa: SSH configurado errado vem antes de "rede", e "conflito" só depois de todas as falhas de remoto.
    // O git roda em inglês (GitExecutor); "conflito" fica de reforço para saída que chegue traduzida.
    static Erro? Conhecido(string texto, string hostPadrao)
    {
        if (texto.Contains("getaddrinfo: atch", StringComparison.OrdinalIgnoreCase)) return SshIncompativel();
        if (texto.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            return new Erro(Mensagens.Ler("GitNaoEhRepositorio"), Mensagens.Ler("GitSemPastaGit"), Mensagens.Ler("GitConfiraCaminho"));

        // O Git também usa "unable to access" ao avisar que não pôde ler arquivos locais como o ignore global.
        var diagnosticos = string.Join('\n', texto.Split('\n').Where(linha =>
            !linha.StartsWith("warning: unable to access ", StringComparison.OrdinalIgnoreCase)));
        var falha = FalhasDoGit.Reconhecer(diagnosticos, hostPadrao);
        return falha.Tipo switch
        {
            TipoDeFalhaGit.ConfiguracaoSsh => SshIncompativel(),
            TipoDeFalhaGit.ChaveDoHost => new Erro(Mensagens.Ler("GitChaveDesconhecida"), falha.Mensagem, Mensagens.Ler("GitConfirmeChave")),
            TipoDeFalhaGit.Acesso => Acesso(texto, falha),
            TipoDeFalhaGit.Repositorio => new Erro(Mensagens.Ler("GitRepositorioNaoEncontrado"), falha.Mensagem, Mensagens.Ler("GitConfiraOrigin")),
            TipoDeFalhaGit.Rede => new Erro(Mensagens.Ler("GitSemConexao"), falha.Mensagem, Mensagens.Ler("GitVerifiqueRede")),
            TipoDeFalhaGit.TagDivergente => new Erro(Mensagens.Ler("GitTagDivergente"), falha.Mensagem, Mensagens.Ler("GitUseAtualizarTags")),
            _ => texto.Contains("conflict", StringComparison.OrdinalIgnoreCase) || texto.Contains("conflito", StringComparison.OrdinalIgnoreCase)
                ? new Erro(Mensagens.Ler("GitConflitoDeMerge"), Mensagens.Ler("GitArquivosComConflito"), Mensagens.Ler("GitResolvaConflitos"))
                : null,
        };
    }

    static Erro Acesso(string texto, FalhaGit falha) =>
        texto.Contains("permission denied (publickey", StringComparison.OrdinalIgnoreCase) || texto.Contains("server refused our key", StringComparison.OrdinalIgnoreCase)
            ? new Erro(Mensagens.Ler("GitChaveRecusada"), falha.Mensagem, Mensagens.Ler("GitCarregueChave"))
            : new Erro(Mensagens.Ler("GitAutenticacaoRecusada"), falha.Mensagem, Mensagens.Ler("GitConfiraCredenciais"));

    static Erro SshIncompativel() => new(
        Mensagens.Ler("GitSshIncompativel"),
        Mensagens.Ler("FalhaSshArgumentos"),
        Mensagens.Ler("GitConfiraSsh"));
}
