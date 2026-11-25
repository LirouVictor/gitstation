using System.ComponentModel;
using System.IO;
using Menage.App.Modulos.OperacoesLote.Formulario;
using System.Windows;
using Menage.App.Controles;
using Menage.Core.Interacao;
using Menage.Core.Projetos;
using Menage.Core.Repos;
using Microsoft.Win32;

namespace Menage.App.Modulos.JanelaPrincipal;

public sealed record LinhaDeProjeto(string Nome, string Caminho, string Grupo);

/// <summary>Adiciona e remove repositórios no catálogo do Menage (nada de arquivos do Git Manager antigo).</summary>
public partial class JanelaDeProjetos : JanelaBase
{
    public const string Id = "projetos.gerenciar";
    const string SemGrupo = "Sem grupo";

    readonly IConfiguracaoDeProjetos _configuracao;
    readonly IServicoDeDialogos _dialogos;
    readonly IServicoDeJanelas _janelas;
    readonly IGit _git;
    readonly AcoesGit _acoes;
    bool _ocupada;

    public JanelaDeProjetos(ContextoDeJanela contexto, IConfiguracaoDeProjetos configuracao,
        IServicoDeDialogos dialogos, IServicoDeJanelas janelas, IGit git, AcoesGit acoes) : base(contexto)
    {
        (_configuracao, _dialogos, _janelas, _git, _acoes) = (configuracao, dialogos, janelas, git, acoes);
        InitializeComponent();
        AtualizarGrupos(SemGrupo);
        Atualizar();
    }

    void Atualizar() => Lista.ItemsSource = _configuracao.Projetos
        .Select(p => new LinhaDeProjeto(p.Nome, p.Caminho, p.Grupos.Count == 0 ? SemGrupo : string.Join(", ", p.Grupos.Select(_configuracao.Catalogo.NomeDoGrupo))))
        .ToList();

    void AtualizarGrupos(string grupo)
    {
        Grupos.ItemsSource = new[] { SemGrupo }.Concat(_configuracao.Catalogo.Grupos.Select(g => g.Nome)).ToList();
        Grupos.SelectedItem = grupo;
    }

    async void AoAdicionar(object sender, RoutedEventArgs e)
    {
        var dialogo = new OpenFolderDialog { Title = "Escolha a pasta do repositório" };
        if (dialogo.ShowDialog(this) != true) return;
        if (!ConsultasGit.EhRepositorio(dialogo.FolderName))
        {
            await _dialogos.InformarAsync("Não é um repositório Git", "A pasta escolhida não tem uma pasta .git.");
            return;
        }

        await CadastrarAsync(dialogo.FolderName);
    }

    async void AoClonar(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        var pedido = new PedidoDeFormulario("Clonar repositório", "Informe a origem e escolha uma pasta vazia.",
            [new CampoTexto("origem", "URL SSH ou HTTPS, ou caminho local", Obrigatorio: true)], "Escolher pasta");
        if (await _janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is not RespostaDeFormulario resposta) return;

        var origem = resposta.Texto("origem").Trim();
        if (Uri.TryCreate(origem, UriKind.Absolute, out var url)
            && url.Scheme is "http" or "https" && url.UserInfo.Length != 0)
        {
            await _dialogos.InformarAsync("Origem inválida", "Use uma URL HTTPS sem credenciais embutidas.");
            return;
        }

        var pasta = new OpenFolderDialog { Title = "Escolha a pasta vazia de destino" };
        if (pasta.ShowDialog(this) != true) return;
        var destino = pasta.FolderName;
        await CriarAsync(destino, Git.Em(destino).Comando("clone").Caminhos([origem, destino]), exigePastaVazia: true);
    });

    async void AoInicializar(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        var pasta = new OpenFolderDialog { Title = "Escolha a pasta para inicializar com Git" };
        if (pasta.ShowDialog(this) != true) return;
        var destino = pasta.FolderName;
        if (!await _dialogos.ConfirmarAsync(new Previa("Inicializar repositório", "Criar um repositório Git local nesta pasta?", [destino]))) return;
        await CriarAsync(destino, Git.Em(destino).Comando("init"), exigePastaVazia: false);
    });

    async Task CriarAsync(string destino, GitArgs comando, bool exigePastaVazia)
    {
        for (var pasta = new DirectoryInfo(destino); pasta is not null; pasta = pasta.Parent)
        {
            if (!ConsultasGit.EhRepositorio(pasta.FullName)) continue;
            await _dialogos.InformarAsync("Pasta dentro de um repositório Git", "Escolha uma pasta fora dos repositórios existentes.");
            return;
        }
        if (exigePastaVazia && Directory.EnumerateFileSystemEntries(destino).Any())
        {
            await _dialogos.InformarAsync("Pasta de destino ocupada", "Escolha uma pasta vazia para clonar.");
            return;
        }

        _ocupada = true;
        Acoes.IsEnabled = false;
        Andamento.Visibility = Visibility.Visible;
        try
        {
            var resultado = await _git.ExecutarAsync(comando);
            if (resultado.EhOk) await CadastrarAsync(destino);
            else await _dialogos.MostrarErroAsync(resultado.Erro);
        }
        finally
        {
            Andamento.Visibility = Visibility.Collapsed;
            Acoes.IsEnabled = true;
            _ocupada = false;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_ocupada) e.Cancel = true;
    }

    async Task CadastrarAsync(string caminho)
    {
        var catalogo = _configuracao.Catalogo;
        var nome = Grupos.Text.Trim();
        var grupos = catalogo.Grupos.ToList();
        if (nome.Length == 0 || nome.Equals(SemGrupo, StringComparison.OrdinalIgnoreCase)) nome = SemGrupo;
        else
        {
            var indice = grupos.FindIndex(g => g.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase));
            if (indice < 0)
                grupos.Add(new GrupoDeProjetos(Guid.NewGuid().ToString("N"), nome) { Projetos = [caminho] });
            else
            {
                var grupo = grupos[indice];
                grupos[indice] = grupo with { Projetos = [.. grupo.Projetos.Append(caminho).Distinct(StringComparer.OrdinalIgnoreCase)] };
                nome = grupo.Nome;
            }
        }
        var repositorios = catalogo.Repositorios.Append(caminho).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (await Salvar(catalogo with { Grupos = grupos, Repositorios = repositorios })) AtualizarGrupos(nome);
    }

    async void AoRemover(object sender, RoutedEventArgs e)
    {
        if (Lista.SelectedItem is not LinhaDeProjeto linha) return;
        bool Diferente(string caminho) => !caminho.Equals(linha.Caminho, StringComparison.OrdinalIgnoreCase);
        var catalogo = _configuracao.Catalogo;
        await Salvar(catalogo with
        {
            Repositorios = [.. catalogo.Repositorios.Where(Diferente)],
            Grupos = [.. catalogo.Grupos.Select(g => g with { Projetos = [.. g.Projetos.Where(Diferente)] })],
            PastasDeBusca = [.. catalogo.PastasDeBusca.Where(Diferente)],
        });
    }

    async Task<bool> Salvar(CatalogoDeProjetos catalogo)
    {
        var r = _configuracao.Salvar(catalogo);
        if (!r.EhOk) await _dialogos.MostrarErroAsync(r.Erro);
        Atualizar();
        return r.EhOk;
    }
}
