using System.Text.RegularExpressions;

namespace GitStation.Core.Operacoes.Excluir;

/// <param name="Nomes">Branches ou tags; se não for branch, procura tag.</param>
/// <param name="ConfirmouExtra">Confirmação reforçada, exigida para main/master/develop/release* e para exclusão sem backup.</param>
public sealed record OpcoesDeExclusao(
    IReadOnlyList<string> Nomes, bool Local = true, bool Remoto = false, bool Backup = true, string PrefixoDoBackup = "backup/", bool ConfirmouExtra = false)
{
    /// <summary>Também envia o backup ao origin quando a branch é apagada lá. Desligado, o backup fica só neste computador.</summary>
    public bool EnviarBackup { get; init; }

    internal IReadOnlyList<PreviaDeExclusao> Previa { get; init; } = [];
}

public sealed record ResultadoDeExclusao(int Excluidos, IReadOnlyList<string> Backups);

public sealed record PreviaDeExclusao(Projeto Projeto, AlvoDeExclusao Alvo);

/// <summary>Exclui branches e tags (local e/ou origin), com backup e prévia. A branch atual nunca é excluída localmente.</summary>
public sealed partial class ExcluirEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, ExclusorDeRefs exclusor, ConsultasGit consultas)
    : OperacaoEmLote<OpcoesDeExclusao, ResultadoDeExclusao>(projetos, dialogos, progresso)
{
    public override string Id => "git.excluir-branches";

    public override string Nome => Mensagens.Ler("ExcluirNome");

    /// <summary>main, master, develop ou release*: pedem confirmação reforçada.</summary>
    public static bool EhSensivel(string nome) => NomesSensiveis().IsMatch(nome.Trim());

    public static bool ExigeConfirmacaoExtra(OpcoesDeExclusao opcoes) => !opcoes.Backup || opcoes.Nomes.Any(EhSensivel);

    /// <summary>Separa nomes digitados: um por linha, ou separados por vírgula, ponto e vírgula ou espaço.</summary>
    public static IReadOnlyList<string> SepararNomes(string texto) =>
        [.. (texto ?? "").Split(['\r', '\n', ',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];

    public async Task<IReadOnlyList<PreviaDeExclusao>> ListarAsync(IEnumerable<Projeto> alvo, OpcoesDeExclusao opcoes, CancellationToken cancelar = default)
    {
        var lista = new List<PreviaDeExclusao>();
        foreach (var projeto in alvo)
        {
            if (!ConsultasGit.EhRepositorio(projeto.Caminho))
            {
                lista.AddRange(opcoes.Nomes.Select(n => new PreviaDeExclusao(projeto, new AlvoDeExclusao(n) { Erro = Mensagens.Ler("ExcluirPastaNaoEncontrada") })));
                continue;
            }

            var origin = opcoes.Remoto ? await exclusor.LerOriginAsync(projeto.Caminho, cancelar) : null;
            var atual = await consultas.BranchAtualAsync(projeto.Caminho, cancelar);
            foreach (var nome in opcoes.Nomes)
                lista.Add(new(projeto, await exclusor.AvaliarAsync(projeto.Caminho, nome, opcoes.Local, opcoes.Remoto, origin, atual, cancelar)));
        }

        return lista;
    }

    protected override Erro? Validar(OpcoesDeExclusao opcoes, IReadOnlyList<Projeto> alvo) =>
        opcoes.Nomes.Count == 0 ? new Erro(Mensagens.Ler("ExcluirInformeNome"))
        : !opcoes.Local && !opcoes.Remoto ? new Erro(Mensagens.Ler("ExcluirEscolhaOnde"), null, Mensagens.Ler("ExcluirMarqueLocalRemoto"))
        : ExigeConfirmacaoExtra(opcoes) && !opcoes.ConfirmouExtra ? new Erro(Mensagens.Ler("ExcluirConfirmacaoReforcada"), Mensagens.Ler("ExcluirBranchSensivel"), Mensagens.Ler("ExcluirConfirmeNoDialogo"))
        : base.Validar(opcoes, alvo);

    protected override async Task<OpcoesDeExclusao> PrepararOpcoesAsync(OpcoesDeExclusao opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        opcoes with { Previa = await ListarAsync(alvo, opcoes, cancelar) };

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDeExclusao opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var detalhes = opcoes.Previa.Select(i => $"{i.Projeto.Nome}: {Descrever(i.Alvo)}").ToList();
        var texto = opcoes.Backup
            ? Mensagens.Formatar("ExcluirComBackup", opcoes.PrefixoDoBackup) + " " + Mensagens.Ler(opcoes.Remoto && opcoes.EnviarBackup ? "BackupTambemNoOrigin" : "BackupSoLocal")
            : Mensagens.Ler("ExcluirSemBackup");
        return Task.FromResult<Previa?>(new Previa(Mensagens.Ler("ExcluirNome"), texto, detalhes) { Destrutiva = true });
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeExclusao>> ExecutarEmProjeto(Projeto projeto, OpcoesDeExclusao opcoes, CancellationToken cancelar)
    {
        var alvos = opcoes.Previa.Where(i => i.Projeto.Caminho == projeto.Caminho).Select(i => i.Alvo);
        var backup = new OpcoesDeBackup(opcoes.Backup, opcoes.PrefixoDoBackup, DateTime.Now, opcoes.EnviarBackup);
        var partes = new List<string>();
        var backups = new List<string>();
        var (excluidos, falhas, avisos) = (0, 0, 0);
        foreach (var alvo in alvos)
        {
            if (alvo.Erro.Length > 0) { falhas++; partes.Add($"{alvo.Nome} - {alvo.Erro}"); continue; }
            if (alvo.Tipo == TipoDeRefAlvo.Nenhum || alvo.Nada) { avisos++; partes.Add($"{alvo.Nome} - {alvo.Aviso}"); continue; }

            var feito = await exclusor.ExcluirAsync(projeto.Caminho, alvo, backup, cancelar);
            backups.AddRange(feito.Backups);
            if (feito.Falhou) falhas++; else excluidos++;
            partes.Add(Texto(alvo, feito));
        }

        var dados = new ResultadoDeExclusao(excluidos, backups);
        var mensagem = string.Join("; ", partes);
        return falhas > 0 ? ResultadoDoProjeto<ResultadoDeExclusao>.Falha(mensagem, null, Mensagens.Ler("VejaASaida")) with { Dados = dados }
            : excluidos == 0 || avisos > 0 ? ResultadoDoProjeto<ResultadoDeExclusao>.Aviso(mensagem, dados)
            : ResultadoDoProjeto<ResultadoDeExclusao>.Ok(dados, mensagem);
    }

    static string Texto(AlvoDeExclusao alvo, ResultadoDaExclusao feito)
    {
        var onde = feito.Feito.Count == 0 ? Mensagens.Ler("ExcluirNadaExcluido") : Mensagens.Formatar("ExcluirExcluida", string.Join(" + ", feito.Feito));
        var backup = feito.Backups.Count > 0 ? Mensagens.Formatar("ExcluirBackupRestaurar", string.Join(", ", feito.Backups), alvo.Nome, feito.Backups[0]) : "";
        return $"{alvo.Rotulo} - {onde}{backup}" + (feito.Detalhe.Length > 0 ? $" | {feito.Detalhe}" : "");
    }

    static string Descrever(AlvoDeExclusao a) =>
        a.Erro.Length > 0 ? $"{a.Nome} - {a.Erro}"
        : a.Tipo == TipoDeRefAlvo.Nenhum || a.Nada ? $"{a.Nome} - {a.Aviso}"
        : Mensagens.Formatar("ExcluirPrevia", a.Rotulo, string.Join(" + ", new[] { a.ExcluirLocal ? $"local {Curto(a.ShaLocal)}" : "", a.ExcluirRemoto ? $"origin {Curto(a.ShaRemoto)}" : "" }.Where(x => x.Length > 0)));

    static string Curto(string sha) => sha[..Math.Min(sha.Length, 9)];

    [GeneratedRegex("^(main|master|develop|release.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NomesSensiveis();
}
