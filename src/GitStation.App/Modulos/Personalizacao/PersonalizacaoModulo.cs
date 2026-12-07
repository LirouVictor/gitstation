using GitStation.App.Localizacao;
using System.Windows;
using GitStation.App.Controles;
using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>
/// Comandos de Personalização. Pílulas, menus e paleta Ctrl+K leem o mesmo catálogo;
/// "Abrir a paleta" também está aqui para o atalho dela ser configurável como os outros.
/// </summary>
public sealed class PersonalizacaoModulo(IServicoDeJanelas janelas, ServicoDeAparencia aparencia) : IModulo
{
    public const string IdAbrir = "personalizacao.abrir";

    public string Nome => "Personalizacao";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        catalogo.Adicionar(Comando("paleta.abrir", Textos.Ler("AbrirPaleta"), "Geral", "Search", () =>
            Application.Current.Windows.OfType<JanelaBase>().FirstOrDefault(j => j.IsActive)?.AbrirPaleta(), "Ctrl+K"));
        // Mesmo id de antes (o atalho trocado pelo usuário continua valendo): abre as Configurações na seção Aparência.
        catalogo.Adicionar(Comando(IdAbrir, Textos.Ler("ComandoPersonalizacaoTemaDestaqueFontesAtalhos"), "Aparencia", "Color",
            () => janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id, Configuracoes.JanelaDeConfiguracoes.SecaoAparencia), "Ctrl+,"));
        catalogo.Adicionar(Comando("aparencia.sistema", Textos.Ler("ComandoTemaSeguirOWindowsClaroOuEscuro"), "Tema", "Desktop", () => Modo(ModoDeTema.Sistema)));
        catalogo.Adicionar(Comando("aparencia.claro", Textos.Ler("ComandoTemaSempreClaro"), "Tema", "WeatherSunny", () => Modo(ModoDeTema.Claro)));
        catalogo.Adicionar(Comando("aparencia.escuro", Textos.Ler("ComandoTemaSempreEscuro"), "Tema", "WeatherMoon", () => Modo(ModoDeTema.Escuro)));
        catalogo.Adicionar(Comando("aparencia.reduzir-movimento", Textos.Ler("ComandoAlternarReduzirMovimento"), "Aparencia", "Flash",
            () => aparencia.Alterar(p => p with { ReduzirMovimento = !p.ReduzirMovimento })));
    }

    void Modo(ModoDeTema modo) => aparencia.Alterar(p => p with { Modo = modo });

    static Comando Comando(string id, string texto, string grupo, string icone, Action acao, string? atalho = null) =>
        new(id, texto, _ =>
        {
            acao();
            return Task.CompletedTask;
        }, grupo, icone, atalho);
}
