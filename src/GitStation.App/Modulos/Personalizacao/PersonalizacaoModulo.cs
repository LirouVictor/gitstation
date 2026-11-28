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

    public string Nome => "Personalização";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        catalogo.Adicionar(Comando("paleta.abrir", "Abrir a paleta de comandos", "Geral", "Search", () =>
            Application.Current.Windows.OfType<JanelaBase>().FirstOrDefault(j => j.IsActive)?.AbrirPaleta(), "Ctrl+K"));
        // Mesmo id de antes (o atalho trocado pelo usuário continua valendo): abre as Configurações na seção Aparência.
        catalogo.Adicionar(Comando(IdAbrir, "Personalização (tema, destaque, fontes, atalhos)", "Aparência", "Color",
            () => janelas.Abrir(Configuracoes.JanelaDeConfiguracoes.Id, Configuracoes.JanelaDeConfiguracoes.SecaoAparencia), "Ctrl+,"));
        catalogo.Adicionar(Comando("aparencia.sistema", "Tema: seguir o Windows (claro ou escuro)", "Tema", "Desktop", () => Modo(ModoDeTema.Sistema)));
        catalogo.Adicionar(Comando("aparencia.claro", "Tema: sempre claro", "Tema", "WeatherSunny", () => Modo(ModoDeTema.Claro)));
        catalogo.Adicionar(Comando("aparencia.escuro", "Tema: sempre escuro", "Tema", "WeatherMoon", () => Modo(ModoDeTema.Escuro)));
        catalogo.Adicionar(Comando("aparencia.reduzir-movimento", "Alternar \"reduzir movimento\"", "Aparência", "Flash",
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
