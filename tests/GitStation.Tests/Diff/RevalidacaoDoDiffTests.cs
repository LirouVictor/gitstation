using System.Text;
using GitStation.Core.Localizacao;

namespace GitStation.Tests.Diff;

/// <summary>
/// Aplicar trecho e copiar patch releem o conteúdo para conferir a prévia, mas não o comparam de novo: se o texto é o
/// mesmo, a comparação da prévia vale; se mudou, a ação é recusada.
/// </summary>
public sealed class RevalidacaoDoDiffTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly ServicoDiff _servico = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    string Caminho(string arquivo) => Path.Combine(_repo.Caminho, arquivo);

    async Task<ArquivoAlterado> Status(string caminho) =>
        (await _servico.ListarAsync(_repo.Caminho)).Valor.Single(a => a.Caminho == caminho);

    async Task<ModeloDiff> Previa(ArquivoAlterado arquivo, EscopoDoDiff escopo) =>
        (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, escopo)).Valor;

    [Theory]
    [InlineData(AcaoTrecho.Adicionar, false)]
    [InlineData(AcaoTrecho.Retirar, false)]
    [InlineData(AcaoTrecho.Descartar, false)]
    [InlineData(AcaoTrecho.Adicionar, true)]
    [InlineData(AcaoTrecho.Descartar, true)]
    public async Task Aplicar_trecho_confere_a_previa_sem_comparar_de_novo(AcaoTrecho acao, bool crlf)
    {
        if (crlf) _repo.Rodar("config", "core.autocrlf", "true");
        var fim = crlf ? "\r\n" : "\n";
        _repo.Commitar("a.txt", $"um{fim}dois{fim}tres{fim}", "base");
        File.WriteAllBytes(Caminho("a.txt"), Encoding.UTF8.GetBytes($"\uFEFFUM{fim}dois  {fim}TRES{fim}"));
        var escopo = EscopoDoDiff.AreaDeTrabalho;
        if (acao == AcaoTrecho.Retirar)
        {
            _repo.Rodar("add", "--", "a.txt");
            escopo = EscopoDoDiff.Staging;
        }
        var arquivo = await Status("a.txt");
        var previa = await Previa(arquivo, escopo);
        var comparacoes = _servico.Comparacoes;

        var resultado = await _servico.AplicarTrechoAsync(_repo.Caminho, arquivo, previa, acao, new HashSet<int> { 3 }, new HashSet<int> { 3 });

        resultado.EhOk.Should().BeTrue(resultado.EhOk ? "" : resultado.Erro.ToString());
        _servico.Comparacoes.Should().Be(comparacoes, "o texto conferido é o da prévia, já comparado");
        var indice = _repo.Rodar("show", ":a.txt");
        var local = File.ReadAllBytes(Caminho("a.txt"));
        switch (acao)
        {
            case AcaoTrecho.Adicionar:
                indice.Should().Be("um\ndois\nTRES");
                local.Should().Equal(Encoding.UTF8.GetBytes($"\uFEFFUM{fim}dois  {fim}TRES{fim}"));
                break;
            case AcaoTrecho.Retirar:
                indice.TrimStart('\uFEFF').Should().Be("UM\ndois  \ntres");
                break;
            default:
                local.Should().Equal(Encoding.UTF8.GetBytes($"\uFEFFUM{fim}dois  {fim}tres{fim}"));
                break;
        }
    }

    [Theory]
    [InlineData(EscopoDoDiff.Todas)]
    [InlineData(EscopoDoDiff.AreaDeTrabalho)]
    public async Task Copiar_patch_confere_a_previa_sem_comparar_de_novo(EscopoDoDiff escopo)
    {
        _repo.Commitar("a.txt", "a\nb\n", "base");
        File.WriteAllText(Caminho("a.txt"), "a\nB\n");
        var arquivo = await Status("a.txt");
        var previa = await Previa(arquivo, escopo);
        var comparacoes = _servico.Comparacoes;

        var patch = await _servico.ObterPatchAsync(_repo.Caminho, arquivo, previa, escopo);

        patch.EhOk.Should().BeTrue();
        patch.Valor.Should().Contain("-b\n+B\n");
        _servico.Comparacoes.Should().Be(comparacoes);
    }

    [Theory]
    [InlineData("outro texto")]
    [InlineData("UM\ndois\nTRES\r\n")]
    [InlineData("\uFEFFUM\ndois\nTRES\n")]
    [InlineData("UM\0\ndois\nTRES\n")]
    public async Task Sem_comparar_de_novo_ainda_recusa_previa_desatualizada(string depois)
    {
        _repo.Commitar("a.txt", "um\ndois\ntres\n", "base");
        File.WriteAllText(Caminho("a.txt"), "UM\ndois\nTRES\n");
        var arquivo = await Status("a.txt");
        var previa = await Previa(arquivo, EscopoDoDiff.AreaDeTrabalho);
        File.WriteAllBytes(Caminho("a.txt"), Encoding.UTF8.GetBytes(depois));

        var descarte = await _servico.AplicarTrechoAsync(_repo.Caminho, arquivo, previa, AcaoTrecho.Descartar, new HashSet<int> { 1 }, new HashSet<int> { 1 });
        var patch = await _servico.ObterPatchAsync(_repo.Caminho, arquivo, previa, EscopoDoDiff.AreaDeTrabalho);

        // O descarte já para no status (a assinatura tem o hash do arquivo); o patch só tem a conferência do conteúdo.
        descarte.EhOk.Should().BeFalse();
        patch.EhOk.Should().BeFalse();
        patch.Erro.Causa.Should().Be(Mensagens.Ler("PatchConteudoMudou"));
        File.ReadAllBytes(Caminho("a.txt")).Should().Equal(Encoding.UTF8.GetBytes(depois));
        _repo.Rodar("diff", "--cached", "--name-only").Should().BeEmpty();
    }

    [Fact]
    public async Task Indice_mudado_depois_da_previa_recusa_adicionar_sem_tocar_no_indice()
    {
        _repo.Commitar("a.txt", "um\ndois\n", "base");
        File.WriteAllText(Caminho("a.txt"), "UM\ndois\n");
        var arquivo = await Status("a.txt");
        var previa = await Previa(arquivo, EscopoDoDiff.AreaDeTrabalho);
        File.WriteAllText(Caminho("a.txt"), "um\nDOIS\n");
        _repo.Rodar("add", "--", "a.txt");
        File.WriteAllText(Caminho("a.txt"), "UM\ndois\n");

        var resultado = await _servico.AplicarTrechoAsync(_repo.Caminho, arquivo, previa, AcaoTrecho.Adicionar, new HashSet<int> { 1 }, new HashSet<int> { 1 });

        resultado.EhOk.Should().BeFalse();
        _repo.Rodar("show", ":a.txt").Should().Be("um\nDOIS");
    }

    [Fact]
    public async Task Previa_e_recarga_continuam_comparando()
    {
        _repo.Commitar("a.txt", "um\n", "base");
        File.WriteAllText(Caminho("a.txt"), "UM\n");
        var arquivo = await Status("a.txt");

        var previa = await Previa(arquivo, EscopoDoDiff.Todas);
        await Previa(arquivo, EscopoDoDiff.Todas);

        _servico.Comparacoes.Should().Be(2);
        previa.Segmentos.Should().ContainSingle(s => !s.Igual);
    }
}
