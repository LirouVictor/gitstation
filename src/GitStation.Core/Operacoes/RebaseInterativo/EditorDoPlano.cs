namespace GitStation.Core.Operacoes.RebaseInterativo;

/// <summary>Resolve uma referência (hash, branch ou tag) para um commit de fora do plano.</summary>
public delegate Task<Resultado<CommitDeFora>> ResolvedorDeCommit(string referencia, CancellationToken ct);

/// <summary>
/// O plano sendo montado na tela, com desfazer e refazer. Cada mudança (ação, ordem, mensagem, texto colado) é um passo
/// do histórico; a tela só lê <see cref="Passos"/> e <see cref="Resultado"/> depois de cada uma.
/// </summary>
public sealed class EditorDoPlano(PreviaDoRebase previa)
{
    sealed record Foto(IReadOnlyList<PassoDoPlano> Passos, IReadOnlyDictionary<string, string> Mensagens);

    readonly Stack<Foto> _desfazer = new();
    readonly Stack<Foto> _refazer = new();
    Foto _atual = new(previa.PassosIniciais, new Dictionary<string, string>(StringComparer.Ordinal));

    public event Action? Mudou;

    public PreviaDoRebase Previa { get; private set; } = previa;

    public IReadOnlyList<PassoDoPlano> Passos => _atual.Passos;

    public IReadOnlyDictionary<string, string> MensagensEditadas => _atual.Mensagens;

    public bool PodeDesfazer => _desfazer.Count > 0;

    public bool PodeRefazer => _refazer.Count > 0;

    public ResultadoDoPlano Resultado => PlanoDeRebase.Montar(Passos, Previa.Mensagens, MensagensEditadas);

    public Erro? Erro => PlanoDeRebase.Validar(Passos, Previa.Plano.Commits.Select(c => c.Hash), Previa.HashesDeFora);

    public string Texto => TextoDoPlano.Escrever(Passos, Previa.Commits);

    /// <summary>Troca a ação dos passos de commit indicados (por posição). Exec e Break não mudam de ação.</summary>
    public void DefinirAcao(IEnumerable<int> posicoes, AcaoDoPasso acao)
    {
        if (acao is AcaoDoPasso.Exec or AcaoDoPasso.Break) return;
        var passos = Passos.ToList();
        var mudou = false;
        foreach (var i in posicoes.Where(i => i >= 0 && i < passos.Count && passos[i].EhCommit && passos[i].Acao != acao))
            (passos[i], mudou) = (passos[i] with { Acao = acao }, true);
        if (mudou) Aplicar(passos, MensagensEditadas);
    }

    /// <summary>Move o bloco selecionado uma posição (sentido -1 ou 1). Devolve as novas posições.</summary>
    public IReadOnlyList<int> Mover(IReadOnlyList<int> posicoes, int sentido)
    {
        var ordenadas = posicoes.Distinct().Order().ToList();
        if (ordenadas.Count == 0 || ordenadas[0] + sentido < 0 || ordenadas[^1] + sentido >= Passos.Count) return ordenadas;
        return MoverPara(ordenadas, sentido < 0 ? ordenadas[0] - 1 : ordenadas[^1] + 2);
    }

    /// <summary>Arrastar: o bloco selecionado vai para antes da posição <paramref name="destino"/> (pode ser o fim).</summary>
    public IReadOnlyList<int> MoverPara(IReadOnlyList<int> posicoes, int destino)
    {
        var ordenadas = posicoes.Distinct().Where(i => i >= 0 && i < Passos.Count).Order().ToList();
        if (ordenadas.Count == 0) return [];
        var bloco = ordenadas.Select(i => Passos[i]).ToList();
        var resto = Passos.Where((_, i) => !ordenadas.Contains(i)).ToList();
        var insercao = Math.Clamp(destino - ordenadas.Count(i => i < destino), 0, resto.Count);
        resto.InsertRange(insercao, bloco);
        if (!resto.SequenceEqual(Passos)) Aplicar(resto, MensagensEditadas);
        return [.. Enumerable.Range(insercao, bloco.Count)];
    }

    public void InserirExec(int posicao, string comando) => Inserir(posicao, new(AcaoDoPasso.Exec, Comando: comando.Trim()));

    public void InserirBreak(int posicao) => Inserir(posicao, new(AcaoDoPasso.Break));

    /// <summary>Exec, break e commit de fora saem do plano; os commits da branch só saem por drop.</summary>
    public bool PodeRemover(PassoDoPlano passo) => !passo.EhCommit || Previa.EhDeFora(passo.Hash);

    public void Remover(IEnumerable<int> posicoes)
    {
        var alvo = posicoes.Where(i => i >= 0 && i < Passos.Count && PodeRemover(Passos[i])).ToHashSet();
        if (alvo.Count > 0) Aplicar([.. Passos.Where((_, i) => !alvo.Contains(i))], MensagensEditadas);
    }

    public void DefinirComando(int posicao, string comando)
    {
        if (posicao < 0 || posicao >= Passos.Count || Passos[posicao].Acao != AcaoDoPasso.Exec || Passos[posicao].Comando == comando) return;
        var passos = Passos.ToList();
        passos[posicao] = passos[posicao] with { Comando = comando };
        Aplicar(passos, MensagensEditadas);
    }

    /// <summary>Mensagem final do commit que abre o grupo. Igual à padrão volta a ser a padrão.</summary>
    public void DefinirMensagem(string hash, string mensagem)
    {
        var mensagens = new Dictionary<string, string>(MensagensEditadas, StringComparer.Ordinal);
        if (mensagem.Trim().Length == 0) mensagens.Remove(hash);
        else mensagens[hash] = mensagem.Trim();
        if (mensagens.Count != MensagensEditadas.Count || !mensagens.All(m => MensagensEditadas.GetValueOrDefault(m.Key) == m.Value))
            Aplicar(Passos, mensagens);
    }

    public void Autosquash()
    {
        var porHash = Previa.Commits.ToDictionary(c => c.Hash, c => c.Assunto, StringComparer.Ordinal);
        var passos = PlanoDeRebase.Autosquash(Passos, h => porHash.GetValueOrDefault(h, ""));
        if (passos.SequenceEqual(Passos)) return;
        Aplicar(passos, MensagensEditadas);
        _ultimoFoiAutosquash = true;
    }

    /// <summary>Há commits "fixup! …", "squash! …" ou "amend! …" para o autosquash organizar.</summary>
    public bool TemMarcasDeAutosquash => Previa.Commits.Any(c => PlanoDeRebase.TemMarcaDeAutosquash(c.Assunto));

    /// <summary>Logo depois do autosquash, desfaz. Depois de outras mudanças, só volta esses commits para Manter, onde estão.</summary>
    public void DesligarAutosquash()
    {
        if (_ultimoFoiAutosquash)
        {
            Desfazer();
            return;
        }
        var marcados = Previa.Commits.Where(c => PlanoDeRebase.TemMarcaDeAutosquash(c.Assunto)).Select(c => c.Hash).ToHashSet(StringComparer.Ordinal);
        DefinirAcao(Passos.Select((p, i) => (p, i)).Where(t => t.p.Combina && marcados.Contains(t.p.Hash)).Select(t => t.i), AcaoDoPasso.Pick);
    }

    bool _ultimoFoiAutosquash;

    /// <summary>
    /// Volta da aba de texto: só troca o plano se o texto estiver certo. Referência que não é de nenhum commit conhecido
    /// (hash, branch ou tag de fora) passa pelo <paramref name="resolver"/>; a que ele aceita entra como commit de fora.
    /// </summary>
    public async Task<LeituraDoTexto> AplicarTextoAsync(string texto, ResolvedorDeCommit? resolver = null, CancellationToken ct = default)
    {
        var apelidos = new Dictionary<string, string>(StringComparer.Ordinal);
        var previa = Previa;
        foreach (var (linha, referencia) in TextoDoPlano.ReferenciasDeFora(texto, previa.Commits))
        {
            if (resolver is null || apelidos.ContainsKey(referencia)) continue;
            var resolvido = await resolver(referencia, ct);
            if (!resolvido.EhOk) return new([], new(linha, resolvido.Erro.Causa));
            apelidos[referencia] = resolvido.Valor.Commit.Hash;
            previa = previa.ComCommitDeFora(resolvido.Valor);
        }

        var leitura = TextoDoPlano.Ler(texto, previa.Commits, [.. previa.Plano.Commits.Select(c => c.Hash)], apelidos);
        if (!leitura.EhOk) return leitura;
        Previa = previa;
        if (!leitura.Passos.SequenceEqual(Passos)) Aplicar(leitura.Passos, MensagensEditadas);
        return leitura;
    }

    /// <summary>"Inserir commit…": um commit de outra branch ou tag entra como pick antes da <paramref name="posicao"/>.</summary>
    public bool InserirDeFora(int posicao, CommitDeFora deFora)
    {
        if (Passos.Any(p => p.EhCommit && p.Hash == deFora.Commit.Hash)) return false;
        Previa = Previa.ComCommitDeFora(deFora);
        Inserir(posicao, new(AcaoDoPasso.Pick, deFora.Commit.Hash));
        return true;
    }

    public void Desfazer() => Trocar(_desfazer, _refazer);

    public void Refazer() => Trocar(_refazer, _desfazer);

    void Inserir(int posicao, PassoDoPlano passo)
    {
        var passos = Passos.ToList();
        passos.Insert(Math.Clamp(posicao, 0, passos.Count), passo);
        Aplicar(passos, MensagensEditadas);
    }

    void Aplicar(IReadOnlyList<PassoDoPlano> passos, IReadOnlyDictionary<string, string> mensagens)
    {
        _desfazer.Push(_atual);
        _refazer.Clear();
        _atual = new(passos, mensagens);
        _ultimoFoiAutosquash = false;
        Mudou?.Invoke();
    }

    void Trocar(Stack<Foto> de, Stack<Foto> para)
    {
        if (de.Count == 0) return;
        _ultimoFoiAutosquash = false;
        para.Push(_atual);
        _atual = de.Pop();
        Mudou?.Invoke();
    }
}
