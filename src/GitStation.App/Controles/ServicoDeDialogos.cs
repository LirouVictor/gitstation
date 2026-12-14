using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using Wpf.Ui.Controls;

namespace GitStation.App.Controles;

/// <summary>
/// Mensagens do app sobre o <see cref="ContentDialog"/> do WPF UI, na janela ativa. Pode ser chamado de
/// qualquer thread. O botão principal é o padrão (Enter) e recebe o foco; Esc equivale a cancelar.
/// </summary>
public sealed class ServicoDeDialogos : IServicoDeDialogos
{
    public async Task<bool> ConfirmarAsync(Previa previa)
    {
        var conteudo = () => new ConteudoDeMensagem(TipoDeSelo.Pergunta, previa.Titulo, previa.Mensagem, detalhes: previa.Detalhes, opcao: previa.Opcao);
        return await MostrarAsync(conteudo, previa.Confirmar ?? Textos.Ler("DialogoConfirmar"), previa.Recusar ?? Textos.Ler("Cancelar"), previa.Destrutiva) == ContentDialogResult.Primary;
    }

    public Task InformarAsync(string titulo, string mensagem) =>
        MostrarAsync(() => new ConteudoDeMensagem(TipoDeSelo.Informacao, titulo, mensagem), "OK");

    public Task MostrarErroAsync(Erro erro) =>
        MostrarAsync(() => new ConteudoDeMensagem(TipoDeSelo.Erro, erro.Causa, erro.Explicacao, erro.AcaoSugerida), "OK");

    public Task MostrarResumoAsync(IResumoDoLote resumo)
    {
        var tipo = resumo.Erros > 0 ? TipoDeSelo.Erro : resumo.Avisos > 0 || resumo.Interrompido ? TipoDeSelo.Aviso : TipoDeSelo.Informacao;
        var fim = resumo.Interrompido ? Textos.Ler("DialogoResumoInterrompido") : string.Empty;
        var texto = Textos.Formatar("DialogoResumoContagem", resumo.Oks, resumo.Avisos, resumo.Erros, fim);
        var linhas = resumo.Linhas.Where(l => l.Situacao != Situacao.Ok).Select(l => $"{l.Projeto}: {l.Mensagem}").ToList();
        return MostrarAsync(() => new ConteudoDeMensagem(tipo, resumo.Operacao, texto, detalhes: linhas), "OK");
    }

    static async Task<ContentDialogResult> MostrarAsync(Func<ConteudoDeMensagem> conteudo, string principal, string? fechar = null, bool destrutiva = false)
    {
        var tela = Application.Current.Dispatcher;
        return await await tela.InvokeAsync(() =>
        {
            var janela = JanelaAtiva() ?? throw new InvalidOperationException("Não há janela aberta para mostrar a mensagem.");
            return janela.MostrarDialogoAsync(host => Montar(host, conteudo(), principal, fechar, destrutiva));
        });
    }

    internal static JanelaBase? JanelaAtiva()
    {
        var janelas = Application.Current.Windows.OfType<JanelaBase>().Where(j => j.IsVisible).ToList();
        return janelas.Find(j => j.IsActive) ?? janelas.Find(j => j == Application.Current.MainWindow) ?? janelas.FirstOrDefault();
    }

    internal static ContentDialog Montar(ContentDialogHost host, ConteudoDeMensagem conteudo, string principal, string? fechar, bool destrutiva = false)
    {
        var dialogo = new ContentDialog(host)
        {
            Content = conteudo,
            // Com um botão só, ele é o de fechar: o do WPF UI aparece sempre, e vazio ficaria um botão em branco.
            PrimaryButtonText = fechar is null ? string.Empty : principal,
            CloseButtonText = fechar ?? principal,
            DefaultButton = fechar is null ? ContentDialogButton.Close : ContentDialogButton.Primary,
            // Confirmação que apaga ou reescreve fica em vermelho, como a decisão de conflito (JanelaDeDecisaoDeConflito).
            PrimaryButtonAppearance = destrutiva ? ControlAppearance.Danger : ControlAppearance.Primary,
            CloseButtonAppearance = fechar is null ? ControlAppearance.Primary : ControlAppearance.Secondary,
        };
        dialogo.Opened += (d, _) => d.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            LigarConfirmarAOpcao(d, conteudo);
            FocarPrincipal(d, conteudo);
        });
        return dialogo;
    }

    /// <summary>
    /// Opção obrigatória ("Remover também…" quando só há isso a remover): o botão de confirmar fica à vista, mas só habilita com a
    /// caixa marcada. O IsPrimaryButtonEnabled do WPF UI esconderia o botão, e ele sumir e voltar ao marcar desorienta. Desabilitado,
    /// o botão segue o padrão do app (as mesmas cores a 45%): as cores de desabilitado do WPF UI apagam o texto no tema claro.
    /// </summary>
    static void LigarConfirmarAOpcao(ContentDialog dialogo, ConteudoDeMensagem conteudo)
    {
        if (conteudo.OpcaoDaPrevia is not { Obrigatoria: true }) return;
        if (Visuais.Descendentes(dialogo).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => b.IsDefault) is not { } botao) return;
        botao.Resources["ButtonBackgroundDisabled"] = botao.Background;
        botao.Resources["ButtonForegroundDisabled"] = botao.Foreground;
        botao.Resources["ButtonBorderBrushDisabled"] = botao.BorderBrush;
        void Aplicar()
        {
            botao.IsEnabled = conteudo.PodeConfirmar;
            botao.Opacity = botao.IsEnabled ? 1 : 0.45;
        }
        Aplicar();
        conteudo.OpcaoMudou += _ => Aplicar();
    }

    /// <summary>Foco no botão principal; desabilitado (opção obrigatória desmarcada), na caixa da opção.</summary>
    static void FocarPrincipal(ContentDialog dialogo, ConteudoDeMensagem conteudo)
    {
        var botao = Visuais.Descendentes(dialogo).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => b.IsDefault);
        if (botao is { IsEnabled: true }) Keyboard.Focus(botao);
        else if (conteudo.OpcaoDaPrevia is not null) Keyboard.Focus(conteudo.CaixaDaOpcao);
    }
}
