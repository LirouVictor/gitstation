using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.App.Tema;
using GitStation.Core.Operacoes.Commit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Modulos.OperacoesLote;

/// <summary>
/// Galeria dos diálogos de lote (chamada pelo modo <c>--galeria-principal</c>): abre cada diálogo com dados de exemplo, sem
/// repositório real, e salva uma imagem por tema em <c>operacoes-lote\</c>. Nenhum botão é clicado.
/// </summary>
public sealed class RoteiroDeOperacoesLote(IServiceProvider servicos, IServicoDeTema tema)
{
    public async Task<IReadOnlyList<string>> ExecutarAsync(Window dono, string pasta)
    {
        var destino = Path.Combine(pasta, "operacoes-lote");
        Directory.CreateDirectory(destino);
        var resultado = new List<string>();
        foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro })
        {
            tema.Trocar(id, animar: false);
            foreach (var (nome, pedido) in Exemplos())
            {
                var janela = servicos.GetRequiredService<JanelaDeFormulario>();
                janela.Owner = dono;
                janela.Receber(pedido);
                (janela.ShowActivated, janela.ShowInTaskbar, janela.WindowStartupLocation, janela.Left, janela.Top) = (false, false, WindowStartupLocation.Manual, -12000, 0);
                janela.Show();
                await Esperar(700);
                Salvar(janela, Path.Combine(destino, $"{nome}-{id}.png"));
                janela.Close();
                resultado.Add($"ok: diálogo {nome} ({id}) capturado");
            }
            resultado.AddRange(await CapturarBuscaAsync(dono, destino, id));
        }

        return resultado;
    }

    async Task<string[]> CapturarBuscaAsync(Window dono, string destino, string id)
    {
        var loja = new GitStation.Core.Projetos.Projeto("loja-web", @"C:\exemplo\loja-web");
        var linha = new LinhaDaBuscaDeCommit(loja, new(
            new("8d0ac48f40d1386e91ce42cff51575599393ac32", "8d0ac48f", "11/12/2026 14:32", "Ana Souza",
                "VENDAS-24350 Ajusta o cálculo do frete para entrega fracionada"),
            ["feature/VENDAS-24350", "origin/develop", "origin/feature/VENDAS-24350"]));
        var janela = servicos.GetRequiredService<JanelaResultadosDaBuscaDeCommit>();
        janela.Owner = dono;
        janela.Receber(new ResultadosDaBuscaDeCommit("VENDAS-24350", true, [linha],
            ["loja-core: O fetch falhou. Busca feita nas referências locais (Sem conexão com o remoto)."]));
        (janela.ShowActivated, janela.ShowInTaskbar, janela.WindowStartupLocation, janela.Left) = (false, false, WindowStartupLocation.Manual, -12000);
        janela.Show();
        try
        {
            await Esperar(700);
            var semSelecao = !janela.VerDiff.IsEnabled;
            janela.Resultados.SelectedIndex = 0;
            await Esperar(200);
            Salvar(janela, Path.Combine(destino, $"busca-commit-{id}.png"));
            var ok = semSelecao && janela.VerDiff.IsEnabled && janela.PainelDeAvisos.IsVisible && janela.Resultados.Columns.Count == 6;
            return [$"{(ok ? "ok" : "FALHOU")}: busca de commit ({id}) mostra seis colunas, aviso e ação ligada à seleção"];
        }
        finally { janela.Close(); }
    }

    IEnumerable<(string Nome, PedidoDeFormulario Pedido)> Exemplos()
    {
        yield return ("nova-branch", AcoesDeBranch.FormularioDeCriacao(["develop", "origin/release"]));

        yield return ("commit", new("Commit em lote", "A mesma mensagem será usada em cada projeto marcado.",
        [
            new CampoInformacao("previa", "Projetos",
            [
                "loja-core (feature/VENDAS-123-tela): 12 versionados, 0 novos",
                "loja-web (feature/VENDAS-123-tela): 12 versionados, 0 novos",
                "loja-dados · detached HEAD",
            ]),
            new CampoTexto("mensagem", "Mensagem do commit", SugestaoDeTicket.DaBranch("feature/VENDAS-123-tela") ?? "", VariasLinhas: true, Obrigatorio: true),
            AcoesDeCommitEPush.CampoDoAmend(null, false),
            AcoesDeCommitEPush.CampoDaBranch(true),
            new CampoOpcoes("escopo", "Arquivos no commit", ["Todos os versionados", "Incluir arquivos novos", "Somente staging"]),
            .. AcoesDeCommitEPush.CamposDeEnvioDoCommit(),
            ArquivosDeExemplo(),
        ], "Criar commits", Altura: 740));

        foreach (var (nome, publicado, marcado) in new[] { ("commit-um-projeto", false, false), ("commit-amend", false, true), ("commit-amend-publicado", true, true) })
            yield return (nome, CommitDeUmProjeto(publicado, marcado));

        yield return ("excluir-branches", new("Excluir branches / tags", "Um nome por linha (ou separados por vírgula). Se não for branch, procura tag.",
        [
            new CampoTexto("nomes", "Nomes", "feature/VENDAS-100\nv1.0-beta", VariasLinhas: true, Obrigatorio: true),
            new CampoCaixa("local", "Excluir neste computador (local)", true),
            new CampoCaixa("remoto", "Excluir também no origin (remoto)"),
            new CampoCaixa("backup", "Criar backup (backup/<nome>-<data>) antes de apagar", true),
            new CampoCaixa("enviarBackup", "Enviar o backup também para o origin", DependeDe: "backup"),
        ], "Ver prévia", Altura: 500));

        yield return ("limpeza", new("Limpeza de branches", "Marque o que deve ser excluído.",
        [
            new CampoLista("itens", "Branches encontradas (as com merge vêm marcadas; as só inativas, não)",
            [
                new("1", "loja-core: feature/VENDAS-90 - com merge em main (Ana, 14/10/2026)", true),
                new("2", "loja-core: bugfix/login - com merge em main (Bruno, 02/09/2026)", true),
                new("3", "loja-web: spike/relatorio - sem commits há 140 dias (Carla, 17/06/2026)", false),
            ]),
            new CampoCaixa("backup", "Fazer backup das que ainda não tiveram merge (backup/<nome>-<data>)", true),
        ], "Excluir marcadas", Largura: 760, Altura: 500));

        yield return ("tags-divergentes", new(Localizacao.Textos.Ler("ComandoAtualizarTagsDivergentes"), Localizacao.Textos.Ler("FerrTagsDivergentesTexto"),
        [
            new CampoLista("tags", Localizacao.Textos.Ler("FerrTagsDivergentesLista"),
            [
                new("1", "loja-core: 9.061-9\n    Local: 3ba8945ed 2026-11-30 \"Versão 9.061-9\"\n    Origin: f1f761d9b 2026-12-04 \"Corrige o cálculo do frete\"", true),
                new("2", "loja-web: 9.061-9\n    Local: 7c0d1e2f3 2026-11-30 \"Versão 9.061-9\"\n    Origin: 0a9b8c7d6 (commit ainda não baixado)", true),
            ]),
            new CampoCaixa("enviarBackup", Localizacao.Textos.Ler("OperacaoEnviarBackupAoOrigin"), Ajuda: Localizacao.Textos.Ler("FerrTagsBackupAjuda")),
        ], Localizacao.Textos.Ler("FerrAtualizarMarcadas"), Largura: 820, Altura: 600));

        yield return ("configuracoes", new("Configurações", "Valem só dentro do GitStation: nenhum hook é instalado nos repositórios.",
        [
            new CampoCaixa("bloquearPush", "Proteção de branches: bloquear push", true),
            new CampoCaixa("bloquearExclusao", "Proteção de branches: bloquear exclusão", true),
            new CampoTexto("branches", "Branches protegidas (uma por linha; aceita * como curinga)", "main\nmaster\ndevelop\nrelease*", VariasLinhas: true),
            new CampoCaixa("validarCommit", "Convenção de commit: exigir tipo ou chave de ticket"),
            new CampoOpcoes("tema", "Tema", ["Escuro", "Claro"], "Escuro"),
        ], "Salvar", Altura: 640));
    }

    /// <summary>Tela de Commit com um projeto: a caixa de amend habilitada, marcada ou não, e o commit local ou já no remoto.</summary>
    PedidoDeFormulario CommitDeUmProjeto(bool publicado, bool marcado)
    {
        var projeto = new GitStation.Core.Projetos.Projeto("loja-core", @"C:\exemplos\loja-core");
        var ultimo = GitStation.Core.Resultado.Ok(new PreviaDeAmend(projeto, "feature/VENDAS-123-tela", "3ba8945ed0c1d2e3f4a5b6c7d8e9f0a1b2c3d4e5",
            "VENDAS-123 Ajusta a tela de pedidos\n\nMostra o desconto por item.", "", publicado ? ["origin/feature/VENDAS-123-tela"] : []));
        return new(Localizacao.Textos.Ler("CommitEmLoteTitulo"), Localizacao.Textos.Ler("OperacaoAMesmaMensagemSeraUsadaEm"),
        [
            new CampoInformacao("previa", Localizacao.Textos.Ler("Projetos"), ["loja-core · feature/VENDAS-123-tela"]),
            new CampoTexto("mensagem", Localizacao.Textos.Ler("MensagemCommit"), "VENDAS-123 ", VariasLinhas: true, Obrigatorio: true),
            AcoesDeCommitEPush.CampoDoAmend(ultimo, marcado),
            AcoesDeCommitEPush.CampoDaBranch(false),
            new CampoOpcoes("escopo", Localizacao.Textos.Ler("OperacaoArquivosNoCommit"), ["Todos os versionados", "Incluir arquivos novos", "Somente staging"]),
            .. AcoesDeCommitEPush.CamposDeEnvioDoCommit(),
            ArquivosDeExemplo(umProjeto: true),
        ], Localizacao.Textos.Ler("CommitEmLoteConfirmar"), Altura: 740);
    }

    /// <summary>Arquivos que não cabem na lista: mostra que só ela rola, sem a rolagem do formulário por fora.</summary>
    CampoArquivosLocais ArquivosDeExemplo(bool umProjeto = false)
    {
        IReadOnlyList<Diff.AlvoDeArquivoLocal> arquivos = [.. Enumerable.Range(1, umProjeto ? 12 : 24).Select(i => new Diff.AlvoDeArquivoLocal(
            umProjeto || i % 2 == 0 ? @"C:\exemplos\loja-core" : @"C:\exemplos\loja-web",
            new($"src/main/servicos/Servico{i}.cs", GitStation.Core.Diff.TipoAlteracao.Modificado) { Linhas = new(i + 2, i / 2) }))];
        return new(arquivos, () => Task.FromResult(arquivos), (_, _, _) => Task.CompletedTask,
            servicos.GetRequiredService<Diff.AcoesEmArquivosLocais>(), "escopo", (_, _) => true, _ => true,
            (_, _, amend) => umProjeto ? new([new("loja-core", 12, null)], amend)
                : new([new("loja-core", 12, null), new("loja-web", 12, null), new("loja-dados", 0, "Falta indicar uma branch")]));
    }

    static void Salvar(Window janela, string arquivo)
    {
        var elemento = (FrameworkElement)VisualTreeHelper.GetChild(janela, 0);
        var dpi = VisualTreeHelper.GetDpi(elemento);
        var imagem = new RenderTargetBitmap(
            (int)Math.Ceiling(elemento.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(elemento.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        imagem.Render(elemento);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var stream = File.Create(arquivo);
        png.Save(stream);
    }

    static async Task Esperar(int ms)
    {
        await Task.Delay(ms);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
