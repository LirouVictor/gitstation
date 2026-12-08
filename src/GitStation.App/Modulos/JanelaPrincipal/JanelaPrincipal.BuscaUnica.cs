using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Opção Busca única: um campo no topo no lugar do botão da paleta e da busca de projeto. Digitar sempre filtra a grade; a lista
/// de comandos (a mesma paleta, só a lista) abre embaixo quando algum comando bate. Desligada, a tela fica como sempre foi.
/// </summary>
public partial class JanelaPrincipal
{
    bool _buscaUnica;
    Action? _atualizarDicas;

    internal bool BuscaUnicaLigada => _buscaUnica;

    void AplicarBuscaUnica(bool ligada)
    {
        _buscaUnica = ligada;
        if (Paleta is { Aberta: true }) Paleta.Fechar();
        BuscaUnica.Visibility = ligada ? Visibility.Visible : Visibility.Collapsed;
        FaixaDaBuscaUnica.Visibility = BuscaUnica.Visibility;
        CampoDeComandos.Visibility = ligada ? Visibility.Collapsed : Visibility.Visible;
        CampoDeBusca.Visibility = ligada ? Visibility.Collapsed : Visibility.Visible;
        // Respiro no topo: o campo não fica colado na borda da janela.
        FaixaDeComandos.Margin = new Thickness(16, ligada ? 8 : 2, 16, 0);
        AncoraDaPaleta = ligada ? BuscaUnica : CampoDeComandos;
        // Atualizar status vai para o lado da busca única (só o ícone; o nome fica na dica e no leitor de tela).
        BotaoAtualizarStatus.Visibility = ligada ? Visibility.Collapsed : Visibility.Visible;
        Cabecalho.SemBusca = ligada;
        AtualizarLinhaDoTitulo();
        _atualizarDicas?.Invoke();
    }

    public override void AbrirPaleta()
    {
        if (!_buscaUnica)
        {
            base.AbrirPaleta();
            return;
        }

        FocarBusca();
        AtualizarListaDeComandos(mostrarTodos: true);
    }

    void FocarBusca()
    {
        var campo = _buscaUnica ? BuscaUnica : CampoDeBusca;
        campo.Focus();
        Keyboard.Focus(campo);
        campo.SelectAll();
    }

    PaletaDeComandosViewModel? ModeloDaLista => Paleta?.DataContext as PaletaDeComandosViewModel;

    /// <summary>Com <paramref name="mostrarTodos"/> (Ctrl+K), a busca vazia lista todos os comandos, como a paleta.</summary>
    void AtualizarListaDeComandos(bool mostrarTodos = false)
    {
        if (!_buscaUnica || Paleta is not { } paleta || ModeloDaLista is not { } lista) return;
        var texto = BuscaUnica.Text.Trim();
        if (texto.Length == 0 && !mostrarTodos)
        {
            paleta.Fechar();
            return;
        }

        lista.Busca = texto;
        if (lista.Itens.Count == 0)
        {
            paleta.Fechar();
            return;
        }

        // A grade sempre filtra; o comando só vem escolhido (Enter executa) quando nenhum projeto bate com o texto.
        lista.Selecionado = texto.Length > 0 && !_modelo.Grade.AlgumCorresponde(texto) ? lista.Itens[0] : null;
        MostrarListaDeComandos();
    }

    /// <summary>Enter, setas e Esc não esperam a pausa da digitação: a grade filtra já com o que está no campo.</summary>
    void AplicarBuscaPendente()
    {
        foreach (var campo in new TextBox[] { BuscaUnica, CampoDeBusca })
            BindingOperations.GetBindingExpression(campo, TextBox.TextProperty)?.UpdateSource();
    }

    // A lista de comandos acompanha cada tecla; a grade espera a pausa da digitação (Delay do binding).
    void AoDigitarNaBuscaUnica(object sender, TextChangedEventArgs e) => AtualizarListaDeComandos();

    void AoTeclaNaBuscaUnica(object sender, KeyEventArgs e)
    {
        var lista = Paleta is { Aberta: true, SoLista: true } ? ModeloDaLista : null;
        switch (e.Key)
        {
            case Key.Down when lista is not null: lista.Mover(1); break;
            case Key.Up when lista is not null: lista.Mover(-1); break;
            case Key.Enter when lista?.Selecionado is not null: lista.ExecutarCommand.Execute(null); break;
            case Key.Down or Key.Enter: FocarGrade(); break;
            default: return;
        }

        e.Handled = true;
    }

    // Esc na busca única fecha a lista e limpa a busca de uma vez (a janela base só fecharia a lista).
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _buscaUnica && NaBuscaUnica(e.OriginalSource) && (BuscaUnica.Text.Length > 0 || Paleta is { Aberta: true }))
        {
            Paleta?.Fechar();
            BuscaUnica.Text = "";
            _modelo.Grade.LimparBusca();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    bool NaBuscaUnica(object? origem) => BuscaUnica.IsKeyboardFocusWithin || (origem is DependencyObject d && (ReferenceEquals(d, BuscaUnica) || BuscaUnica.IsAncestorOf(d)));

    void AoSairDaBuscaUnica(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Paleta is { SoLista: true } paleta && !paleta.Contem(e.NewFocus as DependencyObject)) paleta.Fechar();
    }

    // Executou um comando da lista: o texto era o nome do comando, não um filtro de projetos.
    void AoConcluirComando()
    {
        if (_buscaUnica && Paleta is { SoLista: true }) _modelo.Grade.LimparBusca();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        LigarBuscaUnica();
    }

    void LigarBuscaUnica()
    {
        if (ModeloDaLista is not { } lista) return;
        lista.Concluido += AoConcluirComando;
        Closed += (_, _) => lista.Concluido -= AoConcluirComando;
    }
}
