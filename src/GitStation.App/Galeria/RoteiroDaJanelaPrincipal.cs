using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Tema;
using GitStation.Core.Saida;
using Wpf.Ui.Controls;

namespace GitStation.App.Galeria;

/// <summary>
/// Modo <c>--galeria-principal &lt;pasta&gt;</c>: abre a janela principal com dados de exemplo (nenhum repositório real), tira as capturas
/// (claro/escuro, barra expandida/recolhida, Saída aberta/recolhida) e grava em <c>verificacoes.txt</c> o que foi medido.
/// </summary>
public sealed class RoteiroDaJanelaPrincipal(IServicoDeTema tema, SaidaDeOperacoes saida, JanelaPrincipalViewModel modelo, Modulos.OperacoesLote.RoteiroDeOperacoesLote lote, RoteiroDeParidadeGit paridade, RoteiroDeIconesELayouts iconesELayouts, RoteiroDoLayoutOpcional layoutOpcional, RoteiroDoAplicarPatch aplicarPatch)
{
    readonly List<string> _verificacoes = [];
    JanelaPrincipal _janela = null!;
    string _pasta = "";

    public async Task<int> ExecutarAsync(JanelaPrincipal janela, string pasta)
    {
        (_janela, _pasta) = (janela, pasta);
        Directory.CreateDirectory(pasta);
        try
        {
            await Esperar(900);
            foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro, "solarized-escuro", "solarized-claro", CatalogoDeTemas.IdCafeEscuro, CatalogoDeTemas.IdCafeClaro, "mono-escuro", "mono-claro" })
                await CapturarTemaAsync(id);
            _verificacoes.AddRange(await lote.ExecutarAsync(_janela, pasta));
            _verificacoes.AddRange(await paridade.ExecutarAsync(_janela, pasta));
            _verificacoes.AddRange(await aplicarPatch.ExecutarAsync(_janela, pasta));
            _verificacoes.AddRange(await iconesELayouts.ExecutarAsync(_janela, pasta, Salvar, Esperar));
            _verificacoes.AddRange(await layoutOpcional.ExecutarAsync(_janela, Salvar, Esperar));
        }
        catch (Exception ex)
        {
            _verificacoes.Add($"FALHOU: exceção {ex}");
        }

        await File.WriteAllLinesAsync(Path.Combine(pasta, "verificacoes.txt"), _verificacoes);
        return _verificacoes.Exists(v => v.StartsWith("FALHOU", StringComparison.Ordinal)) ? 1 : 0;
    }

    void Conferir(string nome, bool ok) => _verificacoes.Add($"{(ok ? "ok" : "FALHOU")}: {nome}");

    async Task CapturarTemaAsync(string id)
    {
        tema.Trocar(id, animar: false);
        await Esperar(300);
        PrepararSaida();
        var barra = modelo.BarraLateral;
        var web = barra.Grupos.First(g => g.Id == "WEB");
        barra.AlternarGrupo(web, somar: false);
        await Esperar(500);
        Conferir($"{id}: clicar no grupo WEB marca os 3 projetos do grupo ({web.Texto})", web.Completo && modelo.Grade.QuantidadeMarcada == 3);
        Conferir($"{id}: as pílulas ficam habilitadas com projetos marcados", modelo.Acoes.Acoes[0].Habilitada);
        Conferir($"{id}: Commit fica habilitado com projetos marcados", modelo.Acoes.Acoes[4].Habilitada);
        var console = (SolidColorBrush)_janela.FindResource("Tema.Console");
        Conferir($"{id}: Saída preta", console.Color == Colors.Black);
        Conferir($"{id}: o cartão Configurações entra no Tab e tem nome para leitor de tela", _janela.FindName("CartaoConfiguracoes") is System.Windows.Controls.Border { Focusable: true } cartao && System.Windows.Automation.AutomationProperties.GetName(cartao) == "Configurações");
        Conferir($"{id}: o botão da Saída tem nome acessível", System.Windows.Automation.AutomationProperties.GetName((DependencyObject)_janela.FindName("BotaoSaida")).Length > 0);
        Salvar($"principal-{id}-expandida");
        if (id is CatalogoDeTemas.IdEscuro or CatalogoDeTemas.IdClaro)
            await AvisoComSaidaAbertaAsync(id);
        await LinhaSelecionadaAsync(id);

        await RecolherBarraAsync(id);
        modelo.Saida.Alternar();
        await Esperar(300);
        Conferir($"{id}: Saída recolhida dá o resto à grade", modelo.Saida.AlturaDaSaida <= 40 && modelo.Saida.AlturaDaGrade > 300);
        Salvar($"principal-{id}-saida-recolhida");
        modelo.Saida.Alternar();
        await Esperar(300);

        _janela.AlternarBarra();
        await Esperar(500);
        modelo.Grade.Busca = "zzz";
        await Esperar(300);
        Conferir($"{id}: busca sem resultado mostra o estado vazio", modelo.Grade.SemLinhas && modelo.Grade.TituloVazio.Contains("zzz"));
        Salvar($"principal-{id}-vazio");
        modelo.Grade.Busca = "";
        modelo.BarraLateral.AlternarGrupo(web, somar: false);
        await Esperar(300);
    }

    async Task AvisoComSaidaAbertaAsync(string id)
    {
        var sucesso = id == CatalogoDeTemas.IdEscuro;
        var atividadeSelecionada = _janela.VistaAtividade.IsChecked == true;
        _janela.VistaSaida.IsChecked = true;
        if (!sucesso)
        {
            saida.Escrever("> Pull", TipoDeLinha.Comando);
            saida.Escrever("  × loja-dados: A branch local tem alterações pendentes.", TipoDeLinha.Erro);
        }
        await Esperar(150);
        var saidaAntes = Limites(_janela.MolduraDaSaida);
        _janela.Avisar(sucesso ? "Fetch concluído" : "Pull com erro",
            sucesso ? "2 projetos atualizados." : "1 projeto com erro. Confira os detalhes na Saída.",
            sucesso ? ControlAppearance.Success : ControlAppearance.Danger);
        await Esperar(450);

        if (_janela.AvisosDosProjetos.Content is not Snackbar aviso ||
            aviso.Template.FindName("CartaoDoAviso", aviso) is not FrameworkElement cartao)
        {
            Conferir($"{id}: aviso visível na janela principal", false);
            return;
        }
        var limites = Limites(cartao);
        var acoes = Limites(_janela.AcoesDosProjetos);
        var saidaDepois = Limites(_janela.MolduraDaSaida);
        Conferir($"{id}: aviso a 8–20 px abaixo das ações e recuado à direita",
            aviso.IsShown && limites.Top - acoes.Bottom is >= 8 and <= 20 && acoes.Right - limites.Right is > 0 and <= 20);
        Conferir($"{id}: Saída aberta mantém as dimensões e fica abaixo do aviso",
            _janela.VistaSaida.IsChecked == true && _janela.MolduraDaSaida.IsVisible && saidaDepois.Height > 0 &&
            saidaDepois == saidaAntes && limites.Bottom < saidaDepois.Top);
        Salvar($"principal-{id}-aviso-saida-aberta");
        var fechar = (Button)aviso.Template.FindName("FecharAviso", aviso);
        fechar.Command.Execute(fechar.CommandParameter);
        if (atividadeSelecionada) _janela.VistaAtividade.IsChecked = true;
        await Esperar(300);
    }

    Rect Limites(FrameworkElement elemento) => elemento.TransformToAncestor(_janela).TransformBounds(new Rect(elemento.RenderSize));

    // A linha atual desmarcada mantém o fundo normal mesmo entre linhas marcadas.
    async Task LinhaSelecionadaAsync(string id)
    {
        var desmarcada = _janela.Grade.Items.OfType<ItemDeProjeto>().First(i => !i.Marcado);
        _janela.Grade.SelectedItem = desmarcada;
        await Esperar(300);
        var fundo = (_janela.Grade.ItemContainerGenerator.ContainerFromItem(desmarcada) as System.Windows.Controls.DataGridRow)?.Background as SolidColorBrush;
        var marcada = (SolidColorBrush)_janela.FindResource("Tema.GradeSel");
        Conferir($"{id}: linha selecionada e desmarcada ({desmarcada.Nome}) fica com o fundo normal", (fundo?.Color.A ?? 0) == 0);
        Salvar($"principal-{id}-linha-selecionada");
        _janela.Grade.SelectedItem = null;
    }

    async Task RecolherBarraAsync(string id)
    {
        var passes = 0;
        void AoAtualizar(object? o, EventArgs e) => passes++;
        _janela.LayoutUpdated += AoAtualizar;
        _janela.AlternarBarra();
        await Esperar(600);
        _janela.LayoutUpdated -= AoAtualizar;
        Conferir($"{id}: recolher a barra gasta poucos passes de layout ({passes} em ~600 ms, ~36 quadros)", passes is > 0 and <= 12);
        Conferir($"{id}: a coluna fica no trilho de 56 px ({_janela.ColunaDaBarra:0} px)", Math.Abs(_janela.ColunaDaBarra - 56) < 1);
        Salvar($"principal-{id}-barra-recolhida");
    }

    void PrepararSaida()
    {
        saida.Limpar();
        saida.Escrever("> Fetch", TipoDeLinha.Comando);
        saida.Escrever("[1/3] loja-core…", TipoDeLinha.Fraco);
        saida.Escrever("== Fetch: 2 ok, 1 com aviso, 0 com erro ==", TipoDeLinha.Titulo);
        saida.Escrever("  ✓ loja-core: Atualizado", TipoDeLinha.Ok);
        saida.Escrever("  ✓ loja-web: Já estava atualizado", TipoDeLinha.Ok);
        saida.Escrever("  ! loja-dados: Sem remoto configurado", TipoDeLinha.Aviso);
        saida.Escrever("Texto comum de saída do git.");
        // A galeria não tem operação na Atividade, e vazia o painel abre recolhido: as capturas são do painel aberto.
        modelo.Saida.Abrir();
    }

    void Salvar(string nome)
    {
        var elemento = (FrameworkElement)VisualTreeHelper.GetChild(_janela, 0);
        var dpi = VisualTreeHelper.GetDpi(elemento);
        var imagem = new RenderTargetBitmap(
            (int)Math.Ceiling(elemento.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(elemento.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        imagem.Render(elemento);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var arquivo = File.Create(Path.Combine(_pasta, nome + ".png"));
        png.Save(arquivo);
    }

    static async Task Esperar(int ms)
    {
        await Task.Delay(ms);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
