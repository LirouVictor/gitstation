using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Tema;
using GitStation.Core.Interacao;

namespace GitStation.App.Galeria;

/// <summary>
/// Modo <c>--galeria &lt;pasta&gt;</c>: passa por todos os temas e estados, salva as capturas e grava em
/// <c>verificacoes.txt</c> o que foi exercitado. Teclas entram como eventos roteados, sem teclado real.
/// </summary>
public sealed class RoteiroDaGaleria(
    IServicoDeTema tema, ICatalogoDeTemas temas, IServicoDeDialogos dialogos, IServicoDeJanelas janelas,
    Modulos.Personalizacao.ServicoDeAtalhos atalhos, Core.Comandos.ICatalogoDeComandos catalogo)
{
    readonly List<string> _verificacoes = [];
    string _pasta = string.Empty;
    JanelaDaGaleria _janela = null!;

    public async Task<int> ExecutarAsync(JanelaDaGaleria janela, string pasta)
    {
        (_janela, _pasta) = (janela, pasta);
        Directory.CreateDirectory(pasta);
        await Esperar(900);
        try
        {
            await CapturarTemasAsync();
            foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro }) await CapturarEstadosAsync(id);
            await VerificarTransicaoAsync();
            await VerificarBarraAsync();
            await VerificarCascataAsync();
            await VerificarJanelasAsync();
        }
        catch (Exception ex)
        {
            _verificacoes.Add($"FALHOU: exceção {ex}");
        }

        await File.WriteAllLinesAsync(Path.Combine(pasta, "verificacoes.txt"), _verificacoes);
        return _verificacoes.Exists(v => v.StartsWith("FALHOU", StringComparison.Ordinal)) ? 1 : 0;
    }

    void Conferir(string nome, bool ok) => _verificacoes.Add($"{(ok ? "ok" : "FALHOU")}: {nome}");

    async Task CapturarTemasAsync()
    {
        foreach (var item in temas.Todos)
        {
            tema.Trocar(item.Id, animar: false);
            await Esperar(150);
            Salvar(Raiz(), $"tema-{item.Id}");
            var console = (SolidColorBrush)_janela.FindResource("Tema.Console");
            Conferir($"Saída preta em {item.Id}", console.Color == Colors.Black);
        }
    }

    async Task CapturarEstadosAsync(string id)
    {
        tema.Trocar(id, animar: false);
        await Esperar(150);
        await PaletaAsync(id);
        await DialogosAsync(id);
        await MenuAsync(id);
        _janela.Avisar("Fetch concluído", "12 projetos atualizados.", Wpf.Ui.Controls.ControlAppearance.Success);
        await Esperar(700);
        Salvar(Raiz(), $"estado-aviso-{id}");
    }

    async Task PaletaAsync(string id)
    {
        var paleta = _janela.Paleta!;
        var modelo = (PaletaDeComandosViewModel)paleta.DataContext;
        // O comando paleta.abrir age na janela ativa, e a galeria abre sem ativar (não rouba o foco de quem usa a máquina):
        // confere o atalho no mapa e abre a paleta nesta janela.
        Conferir("Ctrl+K é o atalho da paleta", Comando(ModifierKeys.Control, Key.K) == "paleta.abrir");
        _janela.AbrirPaleta();
        await Esperar(350);
        Conferir("a paleta abre", paleta.Aberta);
        Salvar(Raiz(), $"estado-paleta-{id}");

        modelo.Busca = "sincronizacao projetos";
        await Esperar(100);
        Conferir("busca sem acento e por vários termos", modelo.Itens.Count == 1 && modelo.Itens[0].Comando.Id == "exemplo.sincronizar");

        modelo.Busca = "exemplo";
        await Esperar(150);
        Conferir("item bloqueado por perfil aparece com motivo", modelo.Itens.Any(i => i.Comando.Id == "exemplo.diario" && i.Bloqueado));
        Salvar(Raiz(), $"estado-paleta-bloqueados-{id}");

        modelo.Busca = "zzzz";
        await Esperar(100);
        Conferir("busca sem resultado", modelo.Itens.Count == 0);

        Esc();
        Conferir("Esc fecha a paleta", !paleta.Aberta);
        _janela.AbrirPaleta();
        _janela.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent, Source = _janela });
        Conferir("clique fora fecha a paleta", !paleta.Aberta);
    }

    async Task DialogosAsync(string id)
    {
        var previa = new Previa("Excluir 3 branches?", "As branches abaixo serão apagadas no remoto.", ["feature/a", "feature/b", "feature/c"]);
        var confirmar = dialogos.ConfirmarAsync(previa);
        await Esperar(450);
        var botao = Visuais.Descendentes(_janela.DialogoAberto!).OfType<Button>().FirstOrDefault(b => b.IsDefault);
        Conferir($"foco no botão padrão ({botao?.Content})", botao?.IsKeyboardFocused == true || botao?.IsFocused == true);
        Salvar(Raiz(), $"estado-dialogo-pergunta-{id}");
        Esc();
        Conferir("Esc cancela o diálogo", !await confirmar);

        var erro = dialogos.MostrarErroAsync(new Core.Erro("Push recusado", "O remoto tem commits que você não tem.", "Faça pull e tente de novo."));
        await Esperar(450);
        Salvar(Raiz(), $"estado-dialogo-erro-{id}");
        Esc();
        await erro;

        var informar = dialogos.InformarAsync("Tudo certo", "Os 12 projetos estão atualizados.");
        await Esperar(450);
        Salvar(Raiz(), $"estado-dialogo-info-{id}");
        Esc();
        await informar;
    }

    async Task MenuAsync(string id)
    {
        _janela.Menu.PlacementTarget = _janela;
        _janela.Menu.IsOpen = true;
        await Esperar(350);
        Salvar((FrameworkElement)PresentationSource.FromVisual(_janela.Menu)!.RootVisual, $"estado-menu-{id}");
        _janela.Menu.IsOpen = false;
    }

    async Task VerificarTransicaoAsync()
    {
        var camada = Visuais.Descendentes(_janela).OfType<Image>().First(i => i.Name == "PART_Transicao");
        tema.Trocar("azul-escuro");
        Conferir("troca de tema cobre a janela com a imagem anterior", camada.Visibility == Visibility.Visible);
        await Esperar(120);
        Salvar(Raiz(), "estado-transicao-meio");
        await Esperar(450);
        Conferir("a imagem some depois da dissolução", camada.Visibility == Visibility.Collapsed);

        var antes = tema.Atual;
        await Tecla(ModifierKeys.Control, Key.T);
        Conferir("Ctrl+T vai para o par", tema.Atual.Id == antes.Par);
        await Esperar(450);
    }

    async Task VerificarBarraAsync()
    {
        var barra = _janela.BarraDeTeste;
        Conferir($"barra de 330 px sem texto (modo {barra.Modo})", barra.Modo == ModoDaBarra.SoIcone);
        var (passes, translacao) = (0, 0.0);
        void AoAtualizar(object? o, EventArgs e) => passes++;
        void AoDesenhar(object? o, EventArgs e)
        {
            if (barra.Children[barra.Children.Count - 1].RenderTransform is TranslateTransform t) translacao = Math.Max(translacao, Math.Abs(t.X) + Math.Abs(t.Y));
        }

        barra.Width = 170;
        barra.LayoutUpdated += AoAtualizar;
        CompositionTarget.Rendering += AoDesenhar;
        await Esperar(400);
        barra.LayoutUpdated -= AoAtualizar;
        CompositionTarget.Rendering -= AoDesenhar;
        Conferir($"mudar de modo desliza e gasta poucos passes de layout ({passes} passes, deslocamento {translacao:0} px)", translacao > 0 && passes <= 4);
    }

    async Task VerificarJanelasAsync()
    {
        janelas.Abrir(JanelaDeExemplo.Id, "Primeira abertura");
        janelas.Abrir(JanelaDeExemplo.Id, "Segunda abertura");
        await Esperar(500);
        var abertas = Application.Current.Windows.OfType<JanelaDeExemplo>().ToList();
        Conferir("o mesmo id reaproveita a janela aberta", abertas.Count == 1);

        var camadas = Application.Current.Windows.OfType<JanelaBase>()
            .Select(j => Visuais.Descendentes(j).OfType<Image>().First(i => i.Name == "PART_Transicao")).ToList();
        tema.Trocar("esmeralda-escuro");
        Conferir($"troca de tema dissolve nas {camadas.Count} janelas abertas", camadas.Count == 2 && camadas.TrueForAll(c => c.Visibility == Visibility.Visible));
        await Esperar(500);

        janelas.Fechar(JanelaDeExemplo.Id);
        await Esperar(100);
        Conferir("Fechar fecha a janela do id", !Application.Current.Windows.OfType<JanelaDeExemplo>().Any());

        var dialogo = janelas.AbrirDialogoAsync(JanelaDeExemplo.Id, "Modal");
        await Esperar(500);
        Esc(Application.Current.Windows.OfType<JanelaDeExemplo>().Single());
        Conferir("janela modal fecha com Esc e devolve nulo", await dialogo is null);
    }

    async Task VerificarCascataAsync()
    {
        var lista = _janela.Cascata;
        lista.ItemsSource = Enumerable.Range(1, 8).Select(i => $"Novo item {i}").ToList();
        await Task.Delay(110);
        var opacidades = Enumerable.Range(0, 8).Select(i => lista.ItemContainerGenerator.ContainerFromIndex(i) as UIElement)
            .Select(c => Math.Round(c?.Opacity ?? -1, 2)).ToList();
        Conferir($"entrada em cascata: opacidades no meio da animação [{string.Join(" ", opacidades)}]", opacidades.Distinct().Count() > 1);
        Salvar(Raiz(), "estado-cascata-meio");
        await Esperar(700);
    }

    // Os atalhos saem do catálogo (ServicoDeAtalhos), não de InputBindings. Sem teclado real não dá para simular o Ctrl
    // (Keyboard.Modifiers lê o estado físico), então o roteiro resolve o gesto no mesmo mapa e executa o comando dono.
    async Task Tecla(ModifierKeys modificador, Key tecla)
    {
        var id = Comando(modificador, tecla) ?? throw new InvalidOperationException($"Nenhum comando no atalho {modificador}+{tecla}.");
        await catalogo.Obter(id)!.ExecutarAsync();
    }

    string? Comando(ModifierKeys modificador, Key tecla) => atalhos.Mapa.ComandoDe(new Core.Personalizacao.Gesto(
        modificador.HasFlag(ModifierKeys.Control), modificador.HasFlag(ModifierKeys.Shift), modificador.HasFlag(ModifierKeys.Alt), tecla.ToString()));

    void Esc(Window? janela = null)
    {
        var alvo = janela ?? _janela;
        var fonte = PresentationSource.FromVisual(alvo)!;
        alvo.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, fonte, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    }

    FrameworkElement Raiz() => (FrameworkElement)VisualTreeHelper.GetChild(_janela, 0);

    void Salvar(FrameworkElement elemento, string nome)
    {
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
