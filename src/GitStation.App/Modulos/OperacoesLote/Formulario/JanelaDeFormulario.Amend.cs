using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;

namespace GitStation.App.Modulos.OperacoesLote.Formulario;

public partial class JanelaDeFormulario
{
    (CampoAmend Campo, CheckBox Caixa, TextBlock? Aviso)? _amend;
    (string Titulo, string Descricao, string Confirmar)? _textosDoCommit;
    string _mensagemAntesDoAmend = "";
    bool _trocandoAmend;

    /// <summary>Avisa o rodapé (resumo do commit) quando a caixa de amend muda.</summary>
    event Action? AmendAlterado;

    bool AmendMarcado => _amend is { Campo.Modo: not null, Caixa.IsChecked: true };

    void AdicionarAmend(CampoAmend campo)
    {
        var caixa = new CheckBox { Content = campo.Rotulo, IsEnabled = campo.Modo is not null, Margin = new Thickness(0, 10, 0, 0) };
        AutomationProperties.SetHelpText(caixa, campo.Dica);
        Incluir(caixa);
        var dica = Rotulo(campo.Dica);
        dica.Margin = new Thickness(28, 0, 0, 0);
        dica.TextTrimming = TextTrimming.CharacterEllipsis;
        dica.TextWrapping = campo.Modo is null ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Incluir(dica);
        TextBlock? aviso = null;
        if (campo.Modo?.Aviso is { Length: > 0 } texto)
        {
            aviso = Rotulo(texto);
            aviso.Margin = new Thickness(28, 4, 0, 0);
            aviso.Visibility = Visibility.Collapsed;
            aviso.SetResourceReference(TextBlock.ForegroundProperty, "Tema.Laranja");
            Incluir(aviso);
        }
        _amend = (campo, caixa, aviso);
    }

    void VincularAmend()
    {
        if (_amend is not { Campo.Modo: { } modo } amend) return;
        var mensagem = _textos.Single(t => t.Campo.Chave == amend.Campo.ChaveDaMensagem);
        _textosDoCommit = (Title, Descricao.Text, Confirmar.Content as string ?? "");
        amend.Caixa.Checked += async (_, _) =>
        {
            if (_trocandoAmend) return;
            var digitada = mensagem.Caixa.Text.Trim();
            if (digitada.Length > 0 && digitada != mensagem.Campo.Valor.Trim() && digitada != modo.Mensagem.Trim()
                && !await new DialogosDiff(this).ConfirmarAsync(new(modo.Titulo, Textos.Ler("AmendSubstituirMensagem"), [])))
            {
                _trocandoAmend = true;
                amend.Caixa.IsChecked = false;
                _trocandoAmend = false;
                return;
            }
            _mensagemAntesDoAmend = mensagem.Caixa.Text;
            mensagem.Caixa.Text = modo.Mensagem;
            AplicarAmend(amend.Aviso, modo, ligado: true);
        };
        amend.Caixa.Unchecked += (_, _) =>
        {
            if (_trocandoAmend) return;
            mensagem.Caixa.Text = _mensagemAntesDoAmend;
            AplicarAmend(amend.Aviso, modo, ligado: false);
        };
        if (!amend.Campo.Valor) return;
        _trocandoAmend = true;
        amend.Caixa.IsChecked = true;
        _trocandoAmend = false;
        _mensagemAntesDoAmend = mensagem.Caixa.Text;
        mensagem.Caixa.Text = modo.Mensagem;
        AplicarAmend(amend.Aviso, modo, ligado: true);
    }

    void AplicarAmend(TextBlock? aviso, ModoAmend modo, bool ligado)
    {
        var (titulo, descricao, confirmar) = ligado ? (modo.Titulo, modo.Descricao, modo.Confirmar) : _textosDoCommit!.Value;
        (Title, Descricao.Text, Confirmar.Content) = (titulo, descricao, confirmar);
        if (aviso is not null) aviso.Visibility = ligado ? Visibility.Visible : Visibility.Collapsed;
        foreach (var chave in modo.CaixasBloqueadas ?? [])
        {
            var caixa = _caixas.Single(c => c.Campo.Chave == chave).Caixa;
            if (ligado) caixa.IsChecked = false;
            caixa.IsEnabled = !ligado && (_caixas.Single(c => c.Campo.Chave == chave).Campo.DependeDe is not { } requisito
                || _caixas.Single(c => c.Campo.Chave == requisito).Caixa.IsChecked == true);
            caixa.ToolTip = ligado ? modo.DicaDoBloqueio : null;
            ToolTipService.SetShowOnDisabled(caixa, true);
        }
        AmendAlterado?.Invoke();
    }
}
