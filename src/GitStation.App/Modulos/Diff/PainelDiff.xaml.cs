using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Modulos.Diff.Rolagem;
using GitStation.App.Modulos.Diff.Texto;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

/// <summary>Diff de um arquivo, HEAD x pasta, com a navegação e as chaves. A janela troca o arquivo mostrado com <see cref="MostrarAsync"/>.</summary>
public partial class PainelDiff : UserControl
{
    readonly CoresDiff _cores;
    List<LinhaUnificada> _unificadas = [];

    void AoTrocarColunas(object sender, RoutedEventArgs e) => Desenhar(true);

    void AtualizarColunas(VistaDiff vista)
    {
        var unica = Unificado.IsChecked == true;
        EditorUnificado.Visibility = unica ? Visibility.Visible : Visibility.Collapsed;
        var quebrado = Quebrar.IsChecked == true;
        EditorUnificado.WordWrap = quebrado;
        Quebrado.Visibility = quebrado && !unica ? Visibility.Visible : Visibility.Collapsed;
        Quebrado.ItemsSource = quebrado && !unica ? vista.Esq.Zip(vista.Dir, (e, d) => new LinhaQuebrada(e, d)).ToArray() : null;
        Grade.Visibility = unica || quebrado ? Visibility.Hidden : Visibility.Visible;
        if (!unica) return;
        _unificadas = VistaUnificada.Montar(vista);
        EditorUnificado.Text = string.Join('\n', _unificadas.Select(l => l.Texto));
    }

    sealed record LinhaQuebrada(LinhaVista E, LinhaVista D)
    {
        public string Antes => Rotular(E, "-");
        public string Depois => Rotular(D, "+");
        static string Rotular(LinhaVista linha, string sinal) => linha.Numero == 0 ? linha.Texto :
            $"{linha.Numero} {(linha.Tipo == TipoLinha.Igual ? " " : sinal)} {linha.Texto}";
    }

    void AoAbrirDobraQuebrada(object sender, MouseButtonEventArgs e)
    {
        if (Quebrado.SelectedItem is LinhaQuebrada { D.Tipo: TipoLinha.Dobra } linha) ExpandirDobra(linha.D);
    }

    void AoAbrirDobraUnificada(object sender, MouseButtonEventArgs e)
    {
        var i = EditorUnificado.TextArea.Caret.Line - 1;
        if (i < _unificadas.Count && _unificadas[i].Origem.Tipo == TipoLinha.Dobra) ExpandirDobra(_unificadas[i].Origem);
    }
    readonly Dictionary<int, (int Inicio, int Fim)> _expansoes = [];
    int _contexto = 3;
    readonly HashSet<int> _abertos = [];
    ServicoDiff? _servico;
    internal bool PermiteEditar { get; set; }
    internal event Action? AlterouArquivo;
    ArquivoAlterado? _arquivo;
    string _repo = "";
    RevisoesDoDiff? _revisoes;
    EscopoDoDiff _escopoLocal;
    int _carga;
    ModeloDiff? _modelo;
    VistaDiff? _vista;
    int _atual = -1;
    string? _caminhoDoArquivo;
    PreferenciasDaJanelaServico? _preferencias;
    bool _definindoChaves;

    public PainelDiff()
    {
        _cores = new(this);
        InitializeComponent();
        Esquerdo = new PainelTexto(EditorEsq, _cores);
        Direito = new PainelTexto(EditorDir, _cores);
        EditorEsq.TextArea.SelectionChanged += (_, _) => { if (EditorEsq.SelectionLength > 0) EditorDir.TextArea.ClearSelection(); };
        EditorDir.TextArea.SelectionChanged += (_, _) => { if (EditorDir.SelectionLength > 0) EditorEsq.TextArea.ClearSelection(); };
        LigarHistorico(Esquerdo);
        LigarHistorico(Direito);
        Linguagem.ItemsSource = SintaxeDoDiff.Linguagens;
        Linguagem.SelectedIndex = 0;
        TemaDaSintaxe.SelectedIndex = 0;
        Loaded += (_, _) => AtualizarSintaxe();
        Rolagem = new ControladorRolagem([Esquerdo, Direito], [BarraVEsq, BarraVDir], [BarraHEsq, BarraHDir]);
        Rolagem.Moveu += AoMover;
        Rolagem.LigarRoda(Faixas);
        Rolagem.LigarRoda(ReguaArquivo);
        Esquerdo.DobraClicada += ExpandirDobra;
        Direito.DobraClicada += ExpandirDobra;
        ReguaArquivo.Rolou += AoRegua;
        Aviso.ToolTip = NotasDiff.ExplicacaoDoAviso;
        _cores.Mudou += () => Desenhar(manterPosicao: true);
    }

    public ScrollBar BarraVerticalEsquerda => BarraVEsq;

    public ScrollBar BarraVerticalDireita => BarraVDir;

    public ScrollBar BarraHorizontalEsquerda => BarraHEsq;

    public ScrollBar BarraHorizontalDireita => BarraHDir;

    public Regua ReguaDoArquivo => ReguaArquivo;

    public PainelTexto Esquerdo { get; }

    public PainelTexto Direito { get; }

    public ControladorRolagem Rolagem { get; }

    public ModeloDiff? Modelo => _modelo;

    public VistaDiff? Vista => _vista;

    public int MudancaAtual => _atual;

    public string TextoDaFicha => TextoFicha.Text;

    public void Configurar(ServicoDiff servico, string repo) => (_servico, _repo) = (servico, repo);

    internal void LigarPreferencias(PreferenciasDaJanelaServico? preferencias)
    {
        _preferencias = preferencias;
        if (preferencias is null) return;
        DefinirChaves(preferencias.Valor.RecolherDiff, preferencias.Valor.IgnorarEspacosDiff, preferencias.Valor.IgnorarFimDeLinhaDiff);
        if (preferencias is not null && Enum.TryParse<TemaDeSintaxe>(preferencias.Valor.PaletaDaSintaxe, out var tema) && Enum.IsDefined(tema))
            TemaDaSintaxe.SelectedIndex = (int)tema;
    }

    public void ConfigurarEscopoLocal(EscopoDoDiff escopo)
    {
        _escopoLocal = escopo;
        RotuloEsq.Text = escopo == EscopoDoDiff.AreaDeTrabalho ? "Staging" : "Último commit";
        RotuloDir.Text = escopo == EscopoDoDiff.Staging ? "Staging" : "Área de trabalho";
    }

    public void ConfigurarRevisoes(RevisoesDoDiff revisoes)
    {
        _revisoes = revisoes;
        RotuloEsq.Text = revisoes.Stash ? "Base do stash" : revisoes.Antes is null ? "Primeiro pai" : Encurtar(revisoes.Antes);
        RotuloDir.Text = revisoes.Stash ? $"Stash {Encurtar(revisoes.Depois)}" : Encurtar(revisoes.Depois);
    }

    static string Encurtar(string hash) => hash[..Math.Min(9, hash.Length)];

    public async Task MostrarAsync(ArquivoAlterado arquivo)
    {
        _arquivo = null;
        AcoesTrecho.Visibility = Visibility.Collapsed;
        var carga = ++_carga;
        if (arquivo.Tipo == TipoAlteracao.EmConflito)
        {
            SemDiff("Arquivo em conflito: resolva pela tela de conflito (--conflito).");
            return;
        }
        var resultado = _revisoes is null
            ? await _servico!.MontarLocalAsync(_repo, arquivo, _escopoLocal)
            : await _servico!.MontarRevisoesAsync(_repo, arquivo, _revisoes);
        if (carga != _carga) return; // outro arquivo foi escolhido enquanto este carregava
        if (!resultado.EhOk)
        {
            SemDiff($"Não foi possível abrir o diff de {arquivo.Nome}: {resultado.Erro}");
            return;
        }
        Mostrar(arquivo, resultado.Valor);
    }

    /// <summary>No lugar do editor: arquivo binário, erro ao ler, lista vazia.</summary>
    public void SemDiff(string? texto)
    {
        _carga++;
        BarraBusca.Visibility = Visibility.Collapsed;
        Quebrado.Visibility = Visibility.Collapsed;
        EditorUnificado.Visibility = Visibility.Collapsed;
        AcoesTrecho.Visibility = Visibility.Collapsed;
        PreviaDeImagens.Visibility = Visibility.Collapsed;
        ImagemEsq.Source = ImagemDir.Source = null;
        FerramentasDeTexto.Visibility = texto is null ? Visibility.Visible : Visibility.Collapsed;
        Vazio.Text = texto ?? "";
        Vazio.Visibility = texto is null ? Visibility.Collapsed : Visibility.Visible;
        Grade.Visibility = texto is null ? Visibility.Visible : Visibility.Hidden;
        if (texto is null) return;
        _vista = null;
        _arquivo = null;
        _caminhoDoArquivo = null;
        Esquerdo.ConfigurarSintaxe(null, TemaDeSintaxe.Automatico);
        Direito.ConfigurarSintaxe(null, TemaDeSintaxe.Automatico);
        Aviso.Visibility = Visibility.Collapsed;
        Ficha.Visibility = Visibility.Collapsed;
        Info.Text = "";
    }

    /// <summary>Atalhos do diff; a janela repassa as teclas.</summary>
    public bool Tecla(KeyEventArgs e)
    {
        var tecla = e.Key == Key.System ? e.SystemKey : e.Key;
        var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        if (Keyboard.Modifiers == ModifierKeys.Control && tecla is Key.F or Key.G && FerramentasDeTexto.IsVisible)
            AbrirBusca(tecla == Key.G);
        else if (tecla == Key.Escape && BarraBusca.IsVisible) FecharBusca();
        else if (tecla == Key.F7) Navegar(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
        else if (alt && tecla == Key.Down) Navegar(1);
        else if (alt && tecla == Key.Up) Navegar(-1);
        else return false;
        return true;
    }

    /// <summary>Liga e desliga as chaves por código (roteiro de teste); redesenha mantendo a posição.</summary>
    public void DefinirChaves(bool recolher, bool ignorar, bool? ignorarFim = null)
    {
        _definindoChaves = true;
        ChaveRecolher.IsChecked = recolher;
        ChaveIgnorar.IsChecked = ignorar;
        ChaveFim.IsChecked = ignorarFim ?? ignorar;
        _definindoChaves = false;
        Desenhar(manterPosicao: true);
    }

    public void Navegar(int passo)
    {
        if (_vista is not { Blocos.Count: > 0 } vista || Rolagem.Mapa is not { } mapa) return;
        var h = Direito.AlturaLinha;
        var linhas = vista.Blocos.Select(b => b.DRow).ToList();
        // Pelo ALVO da rolagem, não pela posição do quadro: com a animação ainda no caminho, o 2º e o 3º clique
        // achavam a mudança atual fora da tela e voltavam para ela em vez de avançar.
        var topo = (int)(mapa.Y(1, Rolagem.AlvoU) / h);
        _atual = Navegacao.Proxima(linhas, _atual, topo, (int)(Rolagem.Viewport / h), passo);
        var b = vista.Blocos[_atual];
        var (painel, linha) = b.DRows > 0 || b.ERows == 0 ? (1, b.DRow) : (0, b.ERow);
        var largura = Math.Min(Esquerdo.Vista.ActualWidth, Direito.Vista.ActualWidth);
        var x = NavegacaoHorizontal.Revelar(vista, b, Rolagem.X, largura, Direito.Vista.WideSpaceWidth);
        Rolagem.IrPara(x, mapa.UDaLinha(painel, linha * h));
        Realcar(b);
        if (Quebrado.IsVisible && b.DRow < Quebrado.Items.Count) Quebrado.ScrollIntoView(Quebrado.Items[b.DRow]);
        if (Unificado.IsChecked == true)
        {
            var linhaUnificada = _unificadas.FindIndex(l => ReferenceEquals(l.Origem, b.ERows > 0 ? vista.Esq[b.ERow] : vista.Dir[b.DRow]));
            if (linhaUnificada >= 0) EditorUnificado.ScrollToLine(linhaUnificada + 1);
        }
        ReguaArquivo.DefinirFoco(mapa.Unificado(1, b.DRow * h) / mapa.Altura, Math.Max(1, b.DRows) * h / mapa.Altura);
        Faixas.Atual = _atual;
        AoMover();
        DefinirFicha($"Mudança {_atual + 1} de {vista.Blocos.Count}" + (b.Motivo is null ? "" : $"   •   {b.Motivo}"), b.Motivo is not null);
    }

    internal void Mostrar(ArquivoAlterado arquivo, ModeloDiff modelo)
    {
        EditorEsq.TextArea.ClearSelection();
        EditorDir.TextArea.ClearSelection();
        _arquivo = arquivo;
        _modelo = modelo;
        _abertos.Clear();
        _expansoes.Clear();
        var (esq, dir) = (modelo.Esquerda, modelo.Direita);
        DetalheEsq.Text = arquivo.Caminho + (modelo.Novo ? "   •   não existia na base" : esq is null ? "" : $"   •   {esq.NomeCodificacao} {esq.FimDominante}");
        DetalheDir.Text = modelo.Excluido ? "   •   excluído na comparação" : dir is null ? "" : $"{dir.NomeCodificacao} {dir.FimDominante}" + (modelo.Novo ? "   •   arquivo novo" : "");
        if (modelo.Motivo == SemTexto.Imagem)
        {
            SemDiff("");
            Vazio.Visibility = Visibility.Collapsed;
            PreviaDeImagens.Visibility = Visibility.Visible;
            PreencherImagem(ImagemEsq, SemImagemEsq, modelo.ImagemEsquerda);
            PreencherImagem(ImagemDir, SemImagemDir, modelo.ImagemDireita);
            return;
        }

        if (modelo.Motivo != SemTexto.Nao)
        {
            SemDiff(modelo.Motivo switch
            {
                SemTexto.Binario => "Arquivo binário: o conteúdo não dá para comparar como texto.",
                SemTexto.MuitoGrande => "Arquivo grande demais para comparar aqui (mais de 32 MB).",
                _ => "Sem conteúdo para comparar (submódulo ou caminho que não é um arquivo).",
            });
            return;
        }
        SemDiff(null);
        AbrirExterno.Visibility = PermiteEditar && _escopoLocal != EscopoDoDiff.Staging && modelo.Direita is not null ? Visibility.Visible : Visibility.Collapsed;
        EditarPasta.Visibility = PermiteEditar && _escopoLocal != EscopoDoDiff.Staging && modelo.Direita is not null ? Visibility.Visible : Visibility.Collapsed;
        bool trechoLocal = PermiteEditar && arquivo.Tipo == TipoAlteracao.Modificado && _escopoLocal != EscopoDoDiff.Todas;
        AcoesTrecho.Visibility = trechoLocal ? Visibility.Visible : Visibility.Collapsed;
        AcaoIndice.Content = _escopoLocal == EscopoDoDiff.Staging ? "−" : "+";
        AcaoIndice.ToolTip = _escopoLocal == EscopoDoDiff.Staging ? "Retirar seleção ou trecho da staging" : "Adicionar seleção ou trecho à staging";
        DescartarTrecho.Visibility = _escopoLocal == EscopoDoDiff.AreaDeTrabalho ? Visibility.Visible : Visibility.Collapsed;
        Esquerdo.Fonte = modelo.Esq;
        Direito.Fonte = modelo.Dir;
        _caminhoDoArquivo = arquivo.Caminho;
        AtualizarSintaxe();
        Desenhar(manterPosicao: false);
        // A rolagem já recompõe o mapa ao receber o tamanho final da janela.
        var carga = _carga;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (carga == _carga) Navegar(1);
        });
    }

    void AoMudarSintaxe(object sender, SelectionChangedEventArgs e)
    {
        if (sender == TemaDaSintaxe && TemaDaSintaxe.SelectedIndex >= 0 && _preferencias is { } preferencias)
        {
            var paleta = ((TemaDeSintaxe)TemaDaSintaxe.SelectedIndex).ToString();
            if (preferencias.Valor.PaletaDaSintaxe != paleta) preferencias.Alterar(p => p with { PaletaDaSintaxe = paleta });
        }
        AtualizarSintaxe();
    }

    void AtualizarSintaxe()
    {
        if (_caminhoDoArquivo is null || Linguagem.SelectedItem is not string linguagem || TemaDaSintaxe.SelectedIndex < 0) return;
        var definicao = SintaxeDoDiff.Resolver(_caminhoDoArquivo, linguagem);
        var tema = (TemaDeSintaxe)TemaDaSintaxe.SelectedIndex;
        LinguagemDetectada.Text = linguagem == "Automática" ? definicao?.Name ?? "Texto simples" : "";
        Esquerdo.ConfigurarSintaxe(definicao, tema);
        Direito.ConfigurarSintaxe(definicao, tema);
    }

    static void PreencherImagem(Image imagem, TextBlock mensagem, byte[]? bytes)
    {
        mensagem.Visibility = Visibility.Visible;
        if (bytes is null)
        {
            mensagem.Text = "Sem imagem nesta versão";
            return;
        }

        try
        {
            imagem.Source = DecodificarPrevia(bytes);
            mensagem.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException)
        {
            mensagem.Text = "Prévia indisponível para este arquivo";
        }
    }

    internal static BitmapImage DecodificarPrevia(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var quadro = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var largura = quadro.PixelWidth;
        var altura = quadro.PixelHeight;
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (largura >= altura) bitmap.DecodePixelWidth = Math.Min(largura, 1600);
        else bitmap.DecodePixelHeight = Math.Min(altura, 1600);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    void Desenhar(bool manterPosicao)
    {
        if (_arquivo is null || _modelo is not { Motivo: SemTexto.Nao } modelo) return;
        var linhaArquivo = manterPosicao && _vista is { } antiga ? antiga.LinhaDoArquivo((int)(Rolagem.Y(1) / Direito.AlturaLinha)) : 0;
        var x = manterPosicao ? Rolagem.X : 0;
        var vista = new MontadorVista(modelo, ChaveIgnorar.IsChecked == true, ChaveRecolher.IsChecked == true, _abertos, _contexto, ChaveFim.IsChecked == true, _expansoes).Montar();
        _vista = vista;
        AtualizarColunas(vista);
        var aviso = NotasDiff.Aviso(modelo);
        if (ChaveRecolher.IsChecked == true && _abertos.Count == 0 && vista.Blocos.Count > 0 && !vista.Dir.Any(l => l.Tipo == TipoLinha.Dobra))
            aviso = ("Recolher não tem efeito: não há trecho igual longo o suficiente.  " + aviso).TrimEnd();
        Aviso.Text = aviso;
        Aviso.Visibility = aviso.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var colunas = Math.Max(PainelTexto.Colunas(vista.Esq), PainelTexto.Colunas(vista.Dir));
        Esquerdo.Mostrar(vista.Esq, colunas);
        Direito.Mostrar(vista.Dir, colunas);
        Esquerdo.LimparRealce();
        Direito.LimparRealce();
        _atual = -1;
        Faixas.Configurar(_cores, vista.Blocos);
        var h = Direito.AlturaLinha;
        var largura = (colunas + 2) * Esquerdo.Janela.LarguraCaractere;
        MapaRolagem Criar(double tela) => new(vista.Ancoras, [vista.Esq.Count, vista.Dir.Count], h, tela);
        double Posicao(MapaRolagem m) => manterPosicao ? m.UDeY(1, vista.LinhaDoPainelDireito(linhaArquivo) * h) : 0;
        Rolagem.DefinirMapa(Criar, largura, Posicao, x);
        ReguaArquivo.Configurar(_cores, Marcas(vista, Rolagem.Mapa!, h));
        Info.Text = $"{Core.Plural.De(modelo.Dir.Count, "linha")}   •   {Core.Plural.De(vista.Blocos.Count, "mudança")}   •   +{vista.Adicionadas}  −{vista.Removidas}";
        var n = vista.Blocos.Count;
        DefinirFicha(n == 0 ? "Sem mudanças" : n == 1 ? "1 mudança" : $"{n} mudanças", false);
        AoMover();
    }

    List<MarcaRegua> Marcas(VistaDiff vista, MapaRolagem mapa, double h)
    {
        var marcas = new List<MarcaRegua>(vista.Blocos.Count);
        if (mapa.Altura <= 0) return marcas;
        foreach (var b in vista.Blocos)
        {
            var (painel, linha) = b.DRows > 0 ? (1, b.DRow) : (0, b.ERow);
            var inicio = mapa.Unificado(painel, linha * h) / mapa.Altura;
            var tamanho = Math.Max(b.ERows, b.DRows) * h / mapa.Altura;
            var (e, d) = b.Motivo is not null ? (_cores.Ambar, _cores.Ambar) : (_cores.Perigo, _cores.Sucesso);
            marcas.Add(new(inicio, tamanho, b.ERows > 0 ? e : null, b.DRows > 0 ? d : null));
        }
        return marcas;
    }

    void Realcar(BlocoVista b)
    {
        // Só inserção (ou só remoção): o lado vazio realça a linha onde o trecho entraria.
        Esquerdo.Realcar(b.ERow + 1, b.ERow + Math.Max(1, b.ERows) + 1);
        Direito.Realcar(b.DRow + 1, b.DRow + Math.Max(1, b.DRows) + 1);
    }

    void DefinirFicha(string texto, bool ambar)
    {
        Ficha.Visibility = Visibility.Visible;
        TextoFicha.Text = texto;
        TextoFicha.Foreground = ambar ? _cores.Pincel(_cores.Ambar) : (Brush)FindResource("TextFillColorPrimaryBrush");
    }

    void AoMover()
    {
        if (Rolagem.Mapa is not { Altura: > 0 } mapa) return;
        Faixas.Redesenhar(Rolagem.Y(0), Rolagem.Y(1), Direito.AlturaLinha);
        var tela = Math.Min(1, Rolagem.Viewport / mapa.Altura);
        ReguaArquivo.Posicionar(mapa.Maximo > 0 ? Rolagem.U / mapa.Maximo * (1 - tela) : 0, tela);
    }

    void AoRegua(double fracao, bool arrastando)
    {
        if (Rolagem.Mapa is not { } mapa) return;
        Rolagem.IrPara(Rolagem.X, (fracao * mapa.Altura) - (Rolagem.Viewport / 2), arrastando);
    }

    void AoContexto(object sender, SelectionChangedEventArgs e)
    {
        if (Contexto.SelectedItem is not ComboBoxItem item || !int.TryParse(item.Content?.ToString(), out _contexto)) return;
        _abertos.Clear();
        _expansoes.Clear();
        Desenhar(true);
    }

    void ExpandirDobra(LinhaVista dobra)
    {
        var atual = _expansoes.GetValueOrDefault(dobra.Dobra);
        if (Keyboard.Modifiers == ModifierKeys.Shift) atual.Inicio += 20;
        else if (Keyboard.Modifiers == ModifierKeys.Control) atual.Fim += 20;
        else { AbrirDobra(dobra); return; }
        _expansoes[dobra.Dobra] = atual;
        Desenhar(true);
    }

    void AbrirDobra(LinhaVista dobra)
    {
        _abertos.Add(dobra.Dobra);
        Desenhar(manterPosicao: true);
    }

    // Checked/Unchecked, não Click: o Click só vem do mouse e do teclado. A chave também muda por automação (leitor de
    // tela, UI Automation) e por código, e aí o diff ficava com a vista antiga enquanto a chave mostrava o novo estado.
    void AoChave(object sender, RoutedEventArgs e)
    {
        if (_definindoChaves) return;
        if (sender == ChaveRecolher) _preferencias?.Alterar(p => p with { RecolherDiff = ChaveRecolher.IsChecked == true });
        if (sender == ChaveFim) _preferencias?.Alterar(p => p with { IgnorarFimDeLinhaDiff = ChaveFim.IsChecked == true });
        if (sender == ChaveIgnorar) _preferencias?.Alterar(p => p with { IgnorarEspacosDiff = ChaveIgnorar.IsChecked == true });
        Desenhar(manterPosicao: true);
    }

    void AoAnterior(object sender, RoutedEventArgs e) => Navegar(-1);

    void AoProxima(object sender, RoutedEventArgs e) => Navegar(1);
}
