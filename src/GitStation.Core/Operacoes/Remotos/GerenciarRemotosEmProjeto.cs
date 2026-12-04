namespace GitStation.Core.Operacoes.Remotos;

public enum AcaoDeRemoto { Adicionar, Renomear, AlterarUrl }

public sealed record ConfiguracaoDeRemoto(string Nome, IReadOnlyList<string> Urls)
{
    public string Descricao => Urls.Count == 0 ? Nome : $"{Nome} · {Saida.DetalhesDoGit.OcultarCredenciais(Urls[0])}";
}
public sealed record PlanoDeRemoto(Projeto Projeto, AcaoDeRemoto Acao, string Nome, string Valor, ConfiguracaoDeRemoto? Anterior = null);

public sealed class GerenciarRemotosEmProjeto(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<PlanoDeRemoto, string>(projetos, dialogos, progresso)
{
    public override string Id => "git.remotos";
    public override string Nome => "Gerenciar remotos";
    public override IReadOnlyList<Projeto> ProjetosAlvo(PlanoDeRemoto opcoes) => [opcoes.Projeto];

    public async Task<Resultado<IReadOnlyList<ConfiguracaoDeRemoto>>> ListarAsync(Projeto projeto, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        var nomes = await git.ExecutarAsync(Git.Em(repo).Comando("remote"), cancelar);
        if (!nomes.EhOk) return Resultado.Falha<IReadOnlyList<ConfiguracaoDeRemoto>>(nomes.Erro);
        var remotos = new List<ConfiguracaoDeRemoto>();
        foreach (var nome in nomes.Valor.Linhas())
        {
            var urls = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("config").Opcao("--null").Opcao("--get-all")
                .Opcao("--").Argumento($"remote.{nome}.url"), cancelar);
            if (!urls.Sucesso && urls.CodigoDeSaida != 1)
                return Resultado.Falha<IReadOnlyList<ConfiguracaoDeRemoto>>("Não foi possível ler os endereços dos remotos.");
            remotos.Add(new(nome, urls.Sucesso ? urls.Texto.Split('\0')[..^1] : []));
        }
        return Resultado.Ok<IReadOnlyList<ConfiguracaoDeRemoto>>(remotos);
    }

    protected override async Task<Erro?> ValidarAsync(PlanoDeRemoto plano, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        if (!await NomeValidoAsync(plano.Projeto.Caminho, plano.Nome, cancelar))
            return new Erro("Informe um nome de remoto válido.");
        if (plano.Acao == AcaoDeRemoto.Renomear)
            return await NomeValidoAsync(plano.Projeto.Caminho, plano.Valor, cancelar) && plano.Nome != plano.Valor
                ? null : new Erro("Informe um nome novo e válido.");
        if (string.IsNullOrWhiteSpace(plano.Valor) || plano.Valor.Any(char.IsControl))
            return new Erro("Informe um endereço válido.");
        if (Uri.TryCreate(plano.Valor, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length > 0)
            return new Erro("Informe a URL sem credenciais. Use o gerenciador de credenciais do Git.");
        return null;
    }

    protected override Task<Previa?> MontarPreviaAsync(PlanoDeRemoto plano, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var efeito = plano.Acao switch
        {
            AcaoDeRemoto.Adicionar => "Adiciona um remoto à configuração local.",
            AcaoDeRemoto.Renomear => $"Renomeia o remoto para {plano.Valor} e atualiza suas referências locais.",
            _ => "Altera o primeiro endereço de fetch. Endereços adicionais e a URL de push explícita são preservados.",
        };
        var linhas = new List<string> { plano.Projeto.Nome, plano.Anterior?.Descricao ?? plano.Nome };
        if (plano.Acao != AcaoDeRemoto.Renomear) linhas.Add(Saida.DetalhesDoGit.OcultarCredenciais(plano.Valor));
        return Task.FromResult<Previa?>(new(Nome, efeito, linhas));
    }

    protected override async Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, PlanoDeRemoto plano, CancellationToken cancelar)
    {
        if (await consultas.OperacaoEmAndamentoAsync(projeto.Caminho, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<string>.Falha(andamento);
        var lista = await ListarAsync(projeto, cancelar);
        if (!lista.EhOk) return ResultadoDoProjeto<string>.Falha(lista.Erro);
        var atual = lista.Valor.FirstOrDefault(r => r.Nome == plano.Nome);
        if (plano.Acao == AcaoDeRemoto.Adicionar ? atual is not null
            : atual is null || plano.Anterior is null || !atual.Urls.SequenceEqual(plano.Anterior.Urls))
            return ResultadoDoProjeto<string>.Falha("A configuração do remoto mudou depois da prévia. Abra a edição novamente.");
        if (plano.Acao == AcaoDeRemoto.Renomear && lista.Valor.Any(r => r.Nome == plano.Valor))
            return ResultadoDoProjeto<string>.Falha("Já existe um remoto com o novo nome.");

        var acao = plano.Acao switch { AcaoDeRemoto.Adicionar => "add", AcaoDeRemoto.Renomear => "rename", _ => "set-url" };
        var args = Git.Em(projeto.Caminho).Comando("remote").Comando(acao);
        if (plano.Acao == AcaoDeRemoto.AlterarUrl && atual is { Urls.Count: > 1 })
        {
            var anterior = atual.Urls[0];
            if (atual.Urls.Count(url => url == anterior) > 1)
                return ResultadoDoProjeto<string>.Falha("O primeiro endereço está duplicado. Corrija os endereços repetidos e tente novamente.");
            args = args.Caminhos([plano.Nome, plano.Valor, "^" + System.Text.RegularExpressions.Regex.Escape(anterior) + "$"]);
        }
        else args = args.Caminhos([plano.Nome, plano.Valor]);
        var execucao = await git.ExecutarAsync(args, cancelar);
        return execucao.EhOk ? ResultadoDoProjeto<string>.Ok(plano.Nome, "Configuração do remoto atualizada.")
            : ResultadoDoProjeto<string>.Falha(execucao.Erro);
    }

    async Task<bool> NomeValidoAsync(string repo, string nome, CancellationToken cancelar) =>
        nome.Length > 0 && !nome.StartsWith('-') &&
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("check-ref-format").Argumento($"refs/remotes/{nome}/HEAD"), cancelar)).Sucesso;
}
