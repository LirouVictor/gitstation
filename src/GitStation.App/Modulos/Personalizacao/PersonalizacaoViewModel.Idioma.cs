using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>
/// Idioma da interface. A escolha grava na hora, mas os textos já estão montados no idioma em uso: só mudam ao reiniciar.
/// Enquanto a escolha difere do idioma em uso, a tela mostra o aviso (no idioma em uso e no escolhido) com Reiniciar agora.
/// </summary>
public sealed partial class PersonalizacaoViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMensagemDeReinicio))]
    string _mensagemDeReinicio = "";

    public bool TemMensagemDeReinicio => MensagemDeReinicio.Length > 0;

    public IdiomaDaInterface Idioma
    {
        get => IdiomasDaInterface.Buscar(Preferencias.IdiomaDaInterface);
        set
        {
            if (value is null || value == Idioma) return;
            MensagemDeReinicio = "";
            _aparencia.Alterar(p => p with { IdiomaDaInterface = value.Codigo });
        }
    }

    public bool PrecisaReiniciarParaIdioma => Idioma != IdiomasDaInterface.EmUso;

    /// <summary>Aviso no idioma em uso (o da tela).</summary>
    public string AvisoDeIdioma => PrecisaReiniciarParaIdioma ? Textos.Ler("IdiomaMudaAoReiniciar") : "";

    /// <summary>O mesmo aviso já no idioma escolhido; vazio quando o texto seria igual ao de cima.</summary>
    public string AvisoDeIdiomaNoEscolhido
    {
        get
        {
            var escolhido = Textos.LerEm("IdiomaMudaAoReiniciar", Idioma.Cultura);
            return escolhido == AvisoDeIdioma ? "" : escolhido;
        }
    }

    /// <summary>"Reiniciar agora · Restart now": quem escolheu um idioma que lê melhor acha o botão também.</summary>
    public string TextoDoReiniciar
    {
        get
        {
            var (atual, escolhido) = (Textos.Ler("ReiniciarAgora"), Textos.LerEm("ReiniciarAgora", Idioma.Cultura));
            return atual == escolhido ? atual : $"{atual} · {escolhido}";
        }
    }

    [RelayCommand]
    async Task ReiniciarAgoraAsync()
    {
        if (_reinicio is null) return;
        MensagemDeReinicio = await _reinicio.ReiniciarAsync() ?? "";
    }
}
