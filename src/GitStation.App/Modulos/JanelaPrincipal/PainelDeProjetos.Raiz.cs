using System.IO;
using System.Windows;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using Microsoft.Win32;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Pasta raiz, lista de ocultos e remoção: o que a raiz e as pastas de busca acham some só pelos ocultos.</summary>
public partial class PainelDeProjetos
{
    const string CampoDosRepositorios = "repositorios";

    void MostrarRaiz()
    {
        var raiz = _configuracao.Catalogo.Raiz;
        RaizAtual.Text = raiz.Length == 0 ? Textos.Ler("ProjetoSemRaiz") : Textos.Formatar("ProjetoRaizAtual", raiz);
        RaizAtual.ToolTip = RaizAtual.Text;
        TirarRaiz.IsEnabled = raiz.Length > 0;
    }

    async void AoEscolherRaiz(object sender, RoutedEventArgs e) => await EscolherRaizAsync();

    internal Task EscolherRaizAsync() => _acoes.Proteger(async () =>
    {
        var dialogo = new OpenFolderDialog { Title = Textos.Ler("ProjetoRaizEscolher") };
        if (Directory.Exists(_configuracao.Catalogo.Raiz)) dialogo.InitialDirectory = _configuracao.Catalogo.Raiz;
        if (dialogo.ShowDialog(Window.GetWindow(this)) != true) return;
        var raiz = dialogo.FolderName;

        await DuranteOperacaoAsync(async () =>
        {
            var encontrados = await Task.Run(() => ResolvedorDeProjetos.RepositoriosDaRaiz(raiz));
            if (encontrados.Count == 0)
            {
                await _dialogos.InformarAsync(Textos.Ler("ProjetoNenhumRepositorioEncontrado"), Textos.Ler("ProjetoRaizSemRepositorios"));
                return;
            }

            var mostrados = await EscolherVisiveisAsync(Textos.Ler("ProjetoRaizTitulo"), Textos.Formatar("ProjetoRaizDescricao", raiz),
                encontrados, Textos.Ler("ProjetoRaizConfirmar"));
            if (mostrados is null) return;
            var resultado = _configuracao.SalvarRaiz(raiz, encontrados, mostrados);
            if (!resultado.EhOk) await _dialogos.MostrarErroAsync(resultado.Erro);
            Recarregar();
        });
    });

    async void AoEditarOcultos(object sender, RoutedEventArgs e) => await EditarOcultosAsync();

    internal Task EditarOcultosAsync() => _acoes.Proteger(async () =>
    {
        var catalogo = _configuracao.Catalogo;
        var manuais = catalogo.Repositorios.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Um repositório adicionado à mão aparece mesmo oculto: não faz sentido oferecê-lo aqui.
        var descobertos = (await Task.Run(() => ResolvedorDeProjetos.Descobertos(catalogo))).Where(c => !manuais.Contains(c)).ToArray();
        if (descobertos.Length == 0)
        {
            await _dialogos.InformarAsync(Textos.Ler("ProjetoOcultosTitulo"), Textos.Ler("ProjetoOcultosNenhum"));
            return;
        }

        var mostrados = await EscolherVisiveisAsync(Textos.Ler("ProjetoOcultosTitulo"), Textos.Ler("ProjetoOcultosDescricao"),
            descobertos, Textos.Ler("ProjetoOcultosSalvar"));
        if (mostrados is not null) await Salvar(_configuracao.Catalogo.ComOcultos(descobertos, mostrados));
    });

    async Task<IReadOnlyList<string>?> EscolherVisiveisAsync(string titulo, string descricao, IReadOnlyList<string> caminhos, string confirmar)
    {
        var ocultos = _configuracao.Catalogo.Ocultos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var itens = caminhos.Select(c => new ItemMarcavel(c, $"{Path.GetFileName(c)}  ·  {c}", !ocultos.Contains(c))).ToArray();
        var pedido = new PedidoDeFormulario(titulo, descricao,
            [new CampoLista(CampoDosRepositorios, Textos.Ler("ProjetoMostrarNoDashboard"), itens)], confirmar, Largura: 760, Altura: 640);
        return await _janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is RespostaDeFormulario resposta
            ? resposta.Lista(CampoDosRepositorios)
            : null;
    }

    async void AoTirarRaiz(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        var raiz = _configuracao.Catalogo.Raiz;
        if (raiz.Length == 0) return;
        if (!await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("ProjetoTirarRaizTitulo"), Textos.Ler("ProjetoTirarRaizMensagem"), [raiz]))) return;
        var resultado = _configuracao.SalvarRaiz("", [], []);
        if (!resultado.EhOk) await _dialogos.MostrarErroAsync(resultado.Erro);
        Recarregar();
    });

    async void AoRemover(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        if (Lista.SelectedItems.Count != 1 || Lista.SelectedItem is not LinhaDeProjeto linha) return;
        var catalogo = _configuracao.Catalogo;
        // Sem entrar nos ocultos, o que veio da raiz ou de uma pasta de busca voltaria na próxima leitura.
        var descobertos = await Task.Run(() => ResolvedorDeProjetos.Descobertos(catalogo));
        await Salvar(catalogo.SemProjeto(linha.Caminho, descobertos.Contains(linha.Caminho, StringComparer.OrdinalIgnoreCase)));
    });
}
