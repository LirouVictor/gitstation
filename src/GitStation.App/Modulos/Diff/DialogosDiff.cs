using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Diff;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace GitStation.App.Modulos.Diff;

/// <summary>Diálogos do módulo com o MessageBox do WPF UI, pertencentes à janela de diff ou de conflito.</summary>
public sealed class DialogosDiff(System.Windows.Window? dona = null) : IServicoDeDialogos
{
    public async Task<bool> ConfirmarAsync(Previa previa)
    {
        var caixa = new MessageBox
        {
            Owner = dona,
            Title = previa.Titulo,
            Content = previa.Mensagem,
            PrimaryButtonText = Textos.Ler("DiffSim"),
            CloseButtonText = Textos.Ler("DiffNao"),
            PrimaryButtonAppearance = previa.Destrutiva ? Wpf.Ui.Controls.ControlAppearance.Danger : Wpf.Ui.Controls.ControlAppearance.Primary,
        };
        return await caixa.ShowDialogAsync() == MessageBoxResult.Primary;
    }

    internal async Task<bool?> GravarEdicaoAsync(string arquivo)
    {
        var caixa = new MessageBox
        {
            Owner = dona, Title = Textos.Ler("DiffEdicaoNaoGravada"), Content = Textos.Formatar("DiffConfirmarGravacao", arquivo),
            PrimaryButtonText = Textos.Ler("Salvar"), SecondaryButtonText = Textos.Ler("Descartar"), IsSecondaryButtonEnabled = true,
            CloseButtonText = Textos.Ler("DiffContinuarEditando"),
        };
        return await caixa.ShowDialogAsync() switch
        {
            MessageBoxResult.Primary => true, MessageBoxResult.Secondary => false, _ => null,
        };
    }

    public Task InformarAsync(string titulo, string mensagem) => InformarConteudoAsync(titulo, mensagem);

    internal Task InformarConteudoAsync(string titulo, object conteudo) =>
        new MessageBox { Owner = dona, Title = titulo, Content = conteudo, CloseButtonText = "OK" }.ShowDialogAsync();

    public Task MostrarErroAsync(Erro erro) => InformarAsync(erro.Causa, erro.ToString());

    public Task MostrarResumoAsync(IResumoDoLote resumo) => Task.CompletedTask;

    public async Task<LadoEscolhido?> PerguntarAsync(string titulo, string mensagem, (string Texto, LadoEscolhido Lado) primeira, (string Texto, LadoEscolhido Lado) segunda)
    {
        var caixa = new MessageBox
        {
            Owner = dona,
            Title = titulo,
            Content = mensagem,
            PrimaryButtonText = primeira.Texto,
            SecondaryButtonText = segunda.Texto,
            CloseButtonText = Textos.Ler("DiffDecidirDepois"),
            IsSecondaryButtonEnabled = true,
        };
        return await caixa.ShowDialogAsync() switch
        {
            MessageBoxResult.Primary => primeira.Lado,
            MessageBoxResult.Secondary => segunda.Lado,
            _ => null,
        };
    }
}
