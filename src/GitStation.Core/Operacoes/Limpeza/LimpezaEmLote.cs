using System.Globalization;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Excluir;

namespace GitStation.Core.Operacoes.Limpeza;

/// <param name="Base">Vazia = a branch padrão do origin (HEAD do origin, main, master ou develop).</param>
/// <param name="Dias">Inatividade mínima, em dias, para a branch contar como inativa.</param>
/// <param name="Selecionadas">Chaves (<see cref="ItemDeLimpeza.Chave"/>) marcadas na prévia; só elas são excluídas.</param>
public sealed record OpcoesDeLimpeza(
    string Base = "", bool Mescladas = true, bool Inativas = false, int Dias = 90, bool Local = true, bool Remoto = false,
    bool Backup = true, string PrefixoDoBackup = "backup/", IReadOnlyList<string>? Selecionadas = null, bool ConfirmouExtra = false,
    IReadOnlyList<ItemDeLimpeza>? Previa = null)
{
    /// <summary>Também envia o backup ao origin quando a branch é apagada lá. Desligado, o backup fica só neste computador.</summary>
    public bool EnviarBackup { get; init; }

    /// <summary>Branches locais cujo upstream foi apagado no remoto (o "gone" do git).</summary>
    public bool UpstreamSumiu { get; init; }

    /// <summary>Backups do próprio app (<see cref="PrefixoDoBackup"/>) com <see cref="BranchesParaLimpar.DiasDoBackup"/> dias ou mais.</summary>
    public bool BackupsAntigos { get; init; }

    /// <summary>Projetos a examinar no lugar dos marcados (o cartão da lateral abre a limpeza só dos que têm o que limpar).</summary>
    public IReadOnlyList<Projeto>? Alvo { get; init; }
}

/// <summary>
/// Uma branch candidata. Mescladas vêm marcadas, exceto as de mesmo commit da base; só-inativas vêm desmarcadas. Upstream
/// apagado e backup antigo vêm marcados, a menos que tenham commits que não estão em nenhuma outra branch, tag ou remoto.
/// </summary>
public sealed record ItemDeLimpeza(Projeto Projeto, AlvoDeExclusao Alvo, string Motivo, DateTime Ultimo, string Autor, bool Mesclada, bool Inativa, bool MarcarPadrao)
{
    public string Chave => Projeto.Caminho + "|" + Alvo.Nome;

    public int Dias => (int)(DateTime.Now - Ultimo).TotalDays;
}

public sealed record PreviaDeLimpeza(IReadOnlyList<ItemDeLimpeza> Itens, IReadOnlyList<string> Avisos);

public sealed record ResultadoDeLimpeza(int Excluidas, IReadOnlyList<string> Backups);

/// <summary>
/// Acha branches já mescladas na base e/ou inativas há N dias, em cada projeto, para excluir em massa. Ignora a base, a branch
/// atual, as protegidas e as de backup. A exclusão é a do Excluir (backup, exceto para as mescladas, cujo conteúdo continua existindo).
/// </summary>
public sealed class LimpezaEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, ExclusorDeRefs exclusor, IRegrasDeProtecao regras)
    : OperacaoEmLote<OpcoesDeLimpeza, ResultadoDeLimpeza>(projetos, dialogos, progresso)
{
    static readonly string[] BasesPadrao = ["main", "master", "develop"];

    sealed record InfoRef(string Sha, DateTime Data, string Autor);

    sealed class InfoRamo
    {
        public InfoRef? Local { get; set; }

        public InfoRef? Remoto { get; set; }

        public bool UpstreamSumiu { get; set; }
    }

    public override string Id => "git.limpeza";

    public override string Nome => Mensagens.Ler("LimpezaNome");

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeLimpeza opcoes)
    {
        var marcadas = (opcoes.Selecionadas ?? []).Select(c => c.Split('|')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. (opcoes.Alvo ?? base.ProjetosAlvo(opcoes)).Where(p => marcadas.Contains(p.Caminho))];
    }

    protected override Erro? Validar(OpcoesDeLimpeza opcoes, IReadOnlyList<Projeto> alvo) =>
        (opcoes.Selecionadas ?? []).Count == 0 ? new Erro(Mensagens.Ler("LimpezaNenhumaMarcada"), null, Mensagens.Ler("LimpezaMarqueUma"))
        : !opcoes.Backup && !opcoes.ConfirmouExtra ? new Erro(Mensagens.Ler("LimpezaConfirmacao"), Mensagens.Ler("LimpezaSemBackup"), Mensagens.Ler("ConfirmeNoDialogo"))
        : base.Validar(opcoes, alvo);

    protected override async Task<OpcoesDeLimpeza> PrepararOpcoesAsync(OpcoesDeLimpeza opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        opcoes.Previa is null ? opcoes with { Previa = (await ListarAsync(alvo, opcoes, cancelar)).Itens } : opcoes;

    public async Task<PreviaDeLimpeza> ListarAsync(IEnumerable<Projeto> alvo, OpcoesDeLimpeza opcoes, CancellationToken cancelar = default)
    {
        var itens = new List<ItemDeLimpeza>();
        var avisos = new List<string>();
        foreach (var projeto in alvo)
        {
            if (!ConsultasGit.EhRepositorio(projeto.Caminho)) { avisos.Add(Mensagens.Formatar("PastaDoProjetoNaoEncontrada", projeto.Nome)); continue; }
            var origin = opcoes.Remoto ? await ConsultarOriginAsync(projeto, avisos, cancelar) : null;
            itens.AddRange(await ListarProjetoAsync(projeto, opcoes, avisos, origin, cancelar));
        }

        return new(itens, avisos);
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeLimpeza>> ExecutarEmProjeto(Projeto projeto, OpcoesDeLimpeza opcoes, CancellationToken cancelar)
    {
        var marcadas = (opcoes.Selecionadas ?? []).ToHashSet(StringComparer.Ordinal);
        var itens = opcoes.Previa!.Where(i => i.Projeto.Caminho == projeto.Caminho && marcadas.Contains(i.Chave)).ToList();
        if (itens.Count == 0) return ResultadoDoProjeto<ResultadoDeLimpeza>.Aviso(Mensagens.Ler("LimpezaNenhumaDisponivel"));

        var atuais = (await ListarAsync([projeto], opcoes, cancelar)).Itens.ToDictionary(i => i.Chave, StringComparer.Ordinal);

        var backup = new OpcoesDeBackup(opcoes.Backup, opcoes.PrefixoDoBackup, DateTime.Now, opcoes.EnviarBackup);
        var (feitas, falhas, backups, partes) = (0, 0, new List<string>(), new List<string>());
        foreach (var item in itens)
        {
            if (!atuais.TryGetValue(item.Chave, out var atual) || atual.Alvo != item.Alvo)
            {
                falhas++;
                partes.Add(Mensagens.Formatar("LimpezaMudou", item.Alvo.Nome));
                continue;
            }
            var r = await exclusor.ExcluirAsync(projeto.Caminho, item.Alvo, backup, cancelar);
            backups.AddRange(r.Backups);
            if (r.Falhou) { falhas++; partes.Add($"{item.Alvo.Nome} - {(r.Detalhe.Length > 0 ? r.Detalhe : Mensagens.Ler("Falhou"))}"); }
            else { feitas++; partes.Add($"{item.Alvo.Nome} ({string.Join(" + ", r.Feito)})"); }
        }

        var dados = new ResultadoDeLimpeza(feitas, backups);
        var texto = Mensagens.Formatar("LimpezaTexto", Plural.De(feitas, "BranchesExcluidas"), string.Join(", ", partes)) + (backups.Count > 0 ? Mensagens.Formatar("LimpezaBackups", string.Join(", ", backups)) : "");
        return falhas > 0 ? ResultadoDoProjeto<ResultadoDeLimpeza>.Falha(texto, null, Mensagens.Ler("VejaASaida")) with { Dados = dados } : ResultadoDoProjeto<ResultadoDeLimpeza>.Ok(dados, texto);
    }

    async Task<RefsDoOrigin?> ConsultarOriginAsync(Projeto projeto, List<string> avisos, CancellationToken cancelar)
    {
        var args = Git.Em(projeto.Caminho).Comando("fetch").Opcao("--prune").Argumento("origin").ComTimeout(ConsultasGit.TempoLongo);
        if (!(await git.ExecutarBrutoAsync(args, cancelar)).Sucesso)
        {
            avisos.Add(Mensagens.Formatar("LimpezaSemFetch", projeto.Nome));
            return null;
        }
        var origin = await exclusor.LerOriginAsync(projeto.Caminho, cancelar);
        if (origin.Erro.Length == 0) return origin;
        avisos.Add($"{projeto.Nome}: {origin.Erro}");
        return null;
    }

    async Task<List<ItemDeLimpeza>> ListarProjetoAsync(Projeto projeto, OpcoesDeLimpeza opcoes, List<string> avisos, RefsDoOrigin? origin, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var (baseRef, baseSha) = opcoes.Mescladas ? await EscolherBaseAsync(repo, opcoes.Base.Trim(), cancelar) : ("", "");
        var baseNome = baseRef.Replace("refs/remotes/origin/", "", StringComparison.Ordinal).Replace("refs/heads/", "", StringComparison.Ordinal);
        if (opcoes.Mescladas && baseRef.Length == 0 && !SoSobras(opcoes))
            avisos.Add(Mensagens.Formatar("LimpezaBaseNaoEncontrada", projeto.Nome, opcoes.Base.Length > 0 ? $"\"{opcoes.Base}\" " : "") + (opcoes.Inativas ? Mensagens.Ler("LimpezaSoInativas") : ""));

        var ramos = await LerRamosAsync(repo, cancelar);
        var mescladas = opcoes.Mescladas && baseSha.Length > 0 ? await LerMescladasAsync(repo, baseSha, cancelar) : new HashSet<string>();
        var baseRemotaConfere = origin is not null && origin.Branches.GetValueOrDefault(baseNome) == baseSha;
        var atual = await consultas.BranchAtualAsync(repo, cancelar);
        var itens = new List<ItemDeLimpeza>();
        var sobras = new List<(string Nome, InfoRef Local, string Motivo, bool Backup)>();
        foreach (var (nome, ramo) in ramos.OrderBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (nome == baseNome || nome == atual || regras.Protegida(nome)) continue;
            if (opcoes.PrefixoDoBackup.Trim().Length > 0 && nome.StartsWith(opcoes.PrefixoDoBackup.Trim(), StringComparison.Ordinal))
            {
                if (opcoes.BackupsAntigos && ramo.Local is not null && BranchesParaLimpar.BackupAntigo(nome, DateTimeOffset.Now))
                    sobras.Add((nome, ramo.Local, Mensagens.Formatar("LimpezaBackupAntigo", BranchesParaLimpar.DataDoBackup(nome)!.Value.ToString("d", CultureInfo.CurrentCulture)), true));
                continue;
            }
            if (opcoes.UpstreamSumiu && opcoes.Local && ramo is { Local: { } local, UpstreamSumiu: true }
                && Candidata(projeto, nome, ramo, opcoes, baseSha, baseNome, mescladas, null, baseRemotaConfere) is null)
            {
                sobras.Add((nome, local, Mensagens.Ler("LimpezaUpstreamSumiu"), false));
                continue;
            }
            var urlRemota = opcoes.Remoto && ramo.Remoto is not null && origin is not null && origin.Branches.GetValueOrDefault(nome) == ramo.Remoto.Sha ? origin.UrlDePush : null;
            if (opcoes.Remoto && ramo.Remoto is not null && origin is not null && urlRemota is null)
                avisos.Add(Mensagens.Formatar("LimpezaDiverge", projeto.Nome, nome));
            if (Candidata(projeto, nome, ramo, opcoes, baseSha, baseNome, mescladas, urlRemota, baseRemotaConfere) is { } item) itens.Add(item);
        }

        if (sobras.Count > 0)
        {
            var comExclusivos = await ComCommitsSoNelasAsync(repo, [.. sobras.Select(s => (s.Nome, s.Local.Sha))], cancelar);
            itens.AddRange(sobras.Select(s => Sobra(projeto, s.Nome, s.Local, s.Motivo, s.Backup, comExclusivos.Contains(s.Nome))));
        }
        return [.. itens.OrderBy(i => i.Alvo.Nome, StringComparer.OrdinalIgnoreCase)];
    }

    static bool SoSobras(OpcoesDeLimpeza opcoes) => (opcoes.UpstreamSumiu || opcoes.BackupsAntigos) && !opcoes.Mescladas && !opcoes.Inativas;

    /// <summary>
    /// Upstream apagado ou backup antigo, só neste computador. Commits que não estão em nenhuma outra branch, tag ou remoto
    /// deixam a branch desmarcada e com aviso. O backup de um backup não é feito (seria a mesma coisa com outro nome).
    /// </summary>
    static ItemDeLimpeza Sobra(Projeto projeto, string nome, InfoRef local, string motivo, bool backup, bool soNela)
    {
        var alvo = new AlvoDeExclusao(nome) { Tipo = TipoDeRefAlvo.Branch, ExcluirLocal = true, ShaLocal = local.Sha, DispensaBackup = backup };
        return new(projeto, alvo, soNela ? motivo + Mensagens.Ler("LimpezaCommitsSoNela") : motivo, local.Data, local.Autor, false, false, !soNela);
    }

    /// <summary>
    /// Quais das sobras têm commit que não está em nenhuma outra branch, tag ou remoto. Uma passada só, em vez de um rev-list por
    /// branch contra todas as refs (com centenas de sobras, minutos de CPU cheia): o rev-list lista os commits que só as sobras
    /// alcançam, com os pais; aqui se conta quantas sobras chegam a cada um. Quem chega a um commit que nenhuma outra sobra
    /// alcança tem trabalho só nela. Se o git falhar, todas contam como tendo (ficam desmarcadas).
    /// </summary>
    async Task<HashSet<string>> ComCommitsSoNelasAsync(string repo, IReadOnlyList<(string Nome, string Sha)> sobras, CancellationToken cancelar)
    {
        var todas = sobras.Select(s => s.Nome).ToHashSet(StringComparer.Ordinal);
        var refs = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(refname)%09%(objectname)")
            .Argumento("refs/heads").Argumento("refs/remotes").Argumento("refs/tags"), cancelar);
        if (!refs.Sucesso) return todas;
        var outras = refs.Linhas().Select(l => l.Split('\t')).Where(p => p.Length == 2 && !(p[0].StartsWith("refs/heads/", StringComparison.Ordinal) && todas.Contains(p[0][11..])))
            .Select(p => "^" + p[1].Trim()).Distinct(StringComparer.Ordinal);
        var entrada = string.Join('\n', sobras.Select(s => s.Sha).Distinct(StringComparer.Ordinal).Concat(outras)) + "\n";
        var lista = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-list").Opcao("--parents").Opcao("--stdin")
            .ComEntrada(System.Text.Encoding.ASCII.GetBytes(entrada)).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (!lista.Sucesso) return todas;

        var pais = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var partes in lista.Linhas().Select(l => l.Trim().Split(' ')).Where(p => p[0].Length > 0)) pais[partes[0]] = partes[1..];
        var alcance = sobras.ToDictionary(s => s.Nome, s => Alcancados(s.Sha, pais), StringComparer.Ordinal);
        var quantas = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var commit in alcance.Values.SelectMany(a => a)) quantas[commit] = quantas.GetValueOrDefault(commit) + 1;
        return [.. alcance.Where(a => a.Value.Any(c => quantas[c] == 1)).Select(a => a.Key)];
    }

    /// <summary>Commits do conjunto (só alcançáveis pelas sobras) a que a ponta chega, seguindo os pais dentro dele.</summary>
    static HashSet<string> Alcancados(string ponta, Dictionary<string, string[]> pais)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var pilha = new Stack<string>([ponta]);
        while (pilha.TryPop(out var commit))
            if (pais.TryGetValue(commit, out var acima) && vistos.Add(commit))
                foreach (var pai in acima) pilha.Push(pai);
        return vistos;
    }

    static ItemDeLimpeza? Candidata(Projeto projeto, string nome, InfoRamo ramo, OpcoesDeLimpeza opcoes, string baseSha, string baseNome,
        HashSet<string> mescladasRefs, string? urlRemota, bool baseRemotaConfere)
    {
        bool noLocal = opcoes.Local && ramo.Local is not null, noRemoto = urlRemota is not null;
        if (!noLocal && !noRemoto) return null;

        var mescl = opcoes.Mescladas && baseSha.Length > 0
            && (!noLocal || mescladasRefs.Contains("refs/heads/" + nome)) && (!noRemoto || baseRemotaConfere && mescladasRefs.Contains("refs/remotes/origin/" + nome));
        var mesmoCommit = mescl && ((noLocal && ramo.Local!.Sha == baseSha) || (noRemoto && ramo.Remoto!.Sha == baseSha));
        var recentes = new[] { noLocal ? ramo.Local : null, noRemoto ? ramo.Remoto : null }.OfType<InfoRef>().OrderByDescending(i => i.Data).First();
        var inativa = opcoes.Inativas && (DateTime.Now - recentes.Data).TotalDays >= opcoes.Dias;
        if (!mescl && !inativa) return null;

        var alvo = new AlvoDeExclusao(nome)
        {
            Tipo = TipoDeRefAlvo.Branch, ExcluirLocal = noLocal, ExcluirRemoto = noRemoto,
            ShaLocal = noLocal ? ramo.Local!.Sha : "", ShaRemoto = noRemoto ? ramo.Remoto!.Sha : "", DispensaBackup = mescl,
            UrlRemota = noRemoto ? urlRemota : null,
        };
        var motivos = new List<string>();
        if (mescl) motivos.Add(Mensagens.Formatar(mesmoCommit ? "LimpezaMescladaMesmo" : "LimpezaMesclada", baseNome));
        if (inativa) motivos.Add(Plural.De((int)(DateTime.Now - recentes.Data).TotalDays, "SemCommitsHaDias"));
        return new(projeto, alvo, string.Join(" + ", motivos), recentes.Data, recentes.Autor, mescl, inativa, mescl && !mesmoCommit);
    }

    async Task<(string Ref, string Sha)> EscolherBaseAsync(string repo, string pedida, CancellationToken cancelar)
    {
        var candidatas = new List<string>();
        if (pedida.Length > 0) candidatas.AddRange(["refs/remotes/origin/" + pedida, "refs/heads/" + pedida]);
        else
        {
            var padrao = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("symbolic-ref").Opcao("--quiet").Argumento("refs/remotes/origin/HEAD"), cancelar)).PrimeiraLinha().Trim();
            if (padrao.Length > 0) candidatas.Add(padrao);
            foreach (var n in BasesPadrao) candidatas.Add("refs/remotes/origin/" + n);
        }

        foreach (var candidata in candidatas)
        {
            var sha = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Argumento(candidata + "^{commit}"), cancelar);
            if (sha.Sucesso && sha.PrimeiraLinha().Trim() is { Length: > 0 } hash) return (candidata, hash);
        }

        return ("", "");
    }

    async Task<Dictionary<string, InfoRamo>> LerRamosAsync(string repo, CancellationToken cancelar)
    {
        var ramos = new Dictionary<string, InfoRamo>(StringComparer.Ordinal);
        var lista = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("for-each-ref")
            .Opcao("--format=%(refname)%09%(objectname)%09%(committerdate:unix)%09%(authorname)%09%(upstream:track)").Argumento("refs/heads").Argumento("refs/remotes/origin"), cancelar);
        foreach (var p in lista.Linhas().Select(l => l.Split('\t')).Where(p => p.Length >= 3))
        {
            var ehLocal = p[0].StartsWith("refs/heads/", StringComparison.Ordinal);
            var nome = ehLocal ? p[0][11..] : p[0].StartsWith("refs/remotes/origin/", StringComparison.Ordinal) ? p[0][20..] : "";
            if (nome.Length == 0 || nome == "HEAD") continue;

            _ = long.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix);
            var info = new InfoRef(p[1], DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime, p.Length > 3 ? p[3] : "");
            if (!ramos.TryGetValue(nome, out var ramo)) ramos[nome] = ramo = new InfoRamo();
            if (ehLocal) (ramo.Local, ramo.UpstreamSumiu) = (info, p.Length > 4 && p[4].Contains("gone", StringComparison.Ordinal));
            else ramo.Remoto = info;
        }

        return ramos;
    }

    async Task<HashSet<string>> LerMescladasAsync(string repo, string baseSha, CancellationToken cancelar)
    {
        var lista = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--merged=" + baseSha).Opcao("--format=%(refname)").Argumento("refs/heads").Argumento("refs/remotes/origin"), cancelar);
        return [.. lista.Linhas().Select(l => l.Trim())];
    }
}
