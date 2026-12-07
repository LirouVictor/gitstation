using GitStation.App.Localizacao;
using System.IO;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.Core.Estado;
using GitStation.App.Controles;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using Microsoft.Win32;

namespace GitStation.App.Modulos.JanelaPrincipal;

internal enum AcaoDeCadastro { Adicionar, Clonar }

public sealed partial class LinhaDeProjeto(Projeto projeto, string grupo) : ObservableObject
{
    public Projeto Projeto { get; } = projeto;
    public string Nome => Projeto.Nome;
    public string Caminho => Projeto.Caminho;
    public string Grupo { get; } = grupo;

    public string FonteDaVersao => Projeto.FonteDaVersao is { } fonte
        ? fonte.Propriedade.Length == 0 ? fonte.Arquivo : $"{fonte.Arquivo} · {fonte.Propriedade}"
        : Textos.Ler("ProjetosSemFonte");

    [ObservableProperty]
    string _versao = projeto.FonteDaVersao is null ? "—" : "Lendo…";
}

/// <summary>Adiciona e remove repositórios no catálogo do GitStation.</summary>
public partial class PainelDeProjetos : UserControl
{
    public const string Id = "projetos.gerenciar";
    static string SemGrupo => Core.Localizacao.Mensagens.Ler("GrupoSemGrupo");

    readonly IConfiguracaoDeProjetos _configuracao;
    readonly IServicoDeDialogos _dialogos;
    readonly IServicoDeJanelas _janelas;
    readonly IGit _git;
    readonly AcoesGit _acoes;
    bool _ocupada;
    int _leituraDeVersoes;

    public PainelDeProjetos(IConfiguracaoDeProjetos configuracao,
        IServicoDeDialogos dialogos, IServicoDeJanelas janelas, IGit git, AcoesGit acoes)
    {
        (_configuracao, _dialogos, _janelas, _git, _acoes) = (configuracao, dialogos, janelas, git, acoes);
        InitializeComponent();
        AtualizarGrupos(SemGrupo);
        Atualizar();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) LerVersoesAsync().SemEsperar();
            else _leituraDeVersoes++;
        };
    }

    void Atualizar()
    {
        var selecionadas = Lista.SelectedItems.OfType<LinhaDeProjeto>().Select(l => l.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var linhas = _configuracao.Projetos
            .Select(p => new LinhaDeProjeto(p, p.Grupos.Count == 0 ? SemGrupo : string.Join(", ", p.Grupos.Select(_configuracao.Catalogo.NomeDoGrupo))))
            .ToList();
        Lista.ItemsSource = linhas;
        foreach (var linha in linhas.Where(l => selecionadas.Contains(l.Caminho))) Lista.SelectedItems.Add(linha);
        if (IsVisible) LerVersoesAsync().SemEsperar();
    }

    Task LerVersoesAsync() => _acoes.Proteger(async () =>
    {
        var leitura = ++_leituraDeVersoes;
        var linhas = Lista.Items.OfType<LinhaDeProjeto>().Where(l => l.Projeto.FonteDaVersao is not null).ToArray();
        var valores = new string[linhas.Length];
        await Parallel.ForEachAsync(Enumerable.Range(0, linhas.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (i, ct) =>
                valores[i] = await ArquivoDeVersao.LerDoHeadAsync(_git, linhas[i].Projeto, ct));
        if (leitura != _leituraDeVersoes) return;
        for (var i = 0; i < linhas.Length; i++)
            linhas[i].Versao = valores[i].Length == 0 ? Textos.Ler("ProjetoVersaoIndisponivel") : valores[i];
    });

    void AtualizarGrupos(string grupo)
    {
        Grupos.ItemsSource = new[] { SemGrupo }.Concat(_configuracao.Catalogo.Grupos.Select(g => g.Nome)).ToList();
        Grupos.SelectedItem = grupo;
    }

    public void Recarregar()
    {
        AtualizarGrupos(Grupos.Text);
        Atualizar();
    }

    async void AoAdicionar(object sender, RoutedEventArgs e) => await AdicionarAsync();

    internal Task AdicionarAsync() => _acoes.Proteger(async () =>
    {
        var dialogo = new OpenFolderDialog { Title = Textos.Ler("ProjetoEscolherPastaDeRepositorios") };
        if (dialogo.ShowDialog(Window.GetWindow(this)) != true) return;
        var pasta = dialogo.FolderName;
        if (ConsultasGit.EhRepositorio(pasta))
        {
            await CadastrarAsync([pasta]);
            return;
        }

        await DuranteOperacaoAsync(async () =>
        {
            var (caminhos, avisos) = await Task.Run(() => ResolvedorDeProjetos.DescobrirRepositorios(pasta));
            if (caminhos.Count == 0)
            {
                await _dialogos.InformarAsync(Textos.Ler("ProjetoNenhumRepositorioEncontrado"),
                    avisos.Count == 0 ? Textos.Ler("ProjetoNenhumaSubpastaGit") : avisos[0]);
                return;
            }

            var mensagem = Textos.Formatar(caminhos.Count == 1 ? "ProjetoAdicionarRepositorio" : "ProjetoAdicionarRepositorios", caminhos.Count);
            if (avisos.Count > 0) mensagem += Textos.Formatar(avisos.Count == 1 ? "ProjetoErroAoLerPasta" : "ProjetoErroAoLerPastas", avisos.Count);
            var linhas = caminhos.Take(12).ToList();
            var restantes = caminhos.Count - 12;
            if (restantes > 0) linhas.Add(Textos.Formatar(restantes == 1 ? "ProjetoMaisRepositorio" : "ProjetoMaisRepositorios", restantes));
            if (await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("ProjetoAdicionarDaPasta"), mensagem, linhas)))
                await CadastrarAsync(caminhos);
        });
    });

    async void AoClonar(object sender, RoutedEventArgs e) => await ClonarAsync();

    internal Task ClonarAsync() => _acoes.Proteger(async () =>
    {
        var pedido = new PedidoDeFormulario(Textos.Ler("ProjetoClonarTitulo"), Textos.Ler("ProjetoClonarInformeOrigem"),
            [new CampoTexto("origem", Textos.Ler("ProjetoClonarOrigemCampo"), Obrigatorio: true)], Textos.Ler("ProjetoClonarEscolherPasta"));
        if (await _janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is not RespostaDeFormulario resposta) return;

        var origem = resposta.Texto("origem").Trim();
        if (Uri.TryCreate(origem, UriKind.Absolute, out var url)
            && url.Scheme is "http" or "https" && url.UserInfo.Length != 0)
        {
            await _dialogos.InformarAsync(Textos.Ler("ProjetoClonarOrigemInvalida"), Textos.Ler("ProjetoClonarUsarUrlSemCredenciais"));
            return;
        }

        var pasta = new OpenFolderDialog { Title = Textos.Ler("ProjetoClonarEscolherDestino") };
        if (pasta.ShowDialog(Window.GetWindow(this)) != true) return;
        var destino = pasta.FolderName;
        await CriarAsync(destino, () => new ClonagemDeRepositorio(_git).ClonarAsync(origem, destino), exigePastaVazia: true);
    });

    async void AoInicializar(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        var pasta = new OpenFolderDialog { Title = Textos.Ler("ProjetoInicializarEscolherPasta") };
        if (pasta.ShowDialog(Window.GetWindow(this)) != true) return;
        var destino = pasta.FolderName;
        if (!await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("ProjetoInicializarTitulo"), Textos.Ler("ProjetoInicializarConfirmacao"), [destino]))) return;
        await CriarAsync(destino, () => _git.ExecutarAsync(Git.Em(destino).Comando("init")), exigePastaVazia: false);
    });

    async Task CriarAsync(string destino, Func<Task<Resultado<SaidaProcesso>>> executar, bool exigePastaVazia)
    {
        for (var pasta = new DirectoryInfo(destino); pasta is not null; pasta = pasta.Parent)
        {
            if (!ConsultasGit.EhRepositorio(pasta.FullName)) continue;
            await _dialogos.InformarAsync(Textos.Ler("ProjetoPastaDentroDoRepositorio"), Textos.Ler("ProjetoPastaForaDoRepositorio"));
            return;
        }
        if (exigePastaVazia && Directory.EnumerateFileSystemEntries(destino).Any())
        {
            await _dialogos.InformarAsync(Textos.Ler("ProjetoPastaDeDestinoOcupada"), Textos.Ler("ProjetoEscolherPastaVazia"));
            return;
        }

        await DuranteOperacaoAsync(async () =>
        {
            var resultado = await executar();
            if (resultado.EhOk) await CadastrarAsync([destino]);
            else await _dialogos.MostrarErroAsync(resultado.Erro);
        });
    }

    async Task DuranteOperacaoAsync(Func<Task> executar)
    {
        _ocupada = true;
        Acoes.IsEnabled = false;
        Andamento.Visibility = Visibility.Visible;
        try
        {
            await executar();
        }
        finally
        {
            Andamento.Visibility = Visibility.Collapsed;
            Acoes.IsEnabled = true;
            _ocupada = false;
        }
    }

    public bool Ocupado => _ocupada;

    async Task CadastrarAsync(IReadOnlyList<string> caminhos)
    {
        var (catalogo, nome) = ComGrupo(caminhos);
        var repositorios = catalogo.Repositorios.Concat(caminhos).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (await Salvar(catalogo with { Repositorios = repositorios })) AtualizarGrupos(nome);
    }

    void AoSelecionar(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (AdicionarAoGrupo is null || Remover is null || ConfigurarVersao is null) return;
        AdicionarAoGrupo.IsEnabled = Lista.SelectedItems.Count > 0;
        Remover.IsEnabled = Lista.SelectedItems.Count == 1;
        ConfigurarVersao.IsEnabled = Lista.SelectedItems.Count > 0;
    }

    async void AoConfigurarVersao(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        var linhas = Lista.SelectedItems.OfType<LinhaDeProjeto>().ToArray();
        if (linhas.Length == 0) return;
        var caminhos = linhas.Select(l => l.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fontes = _configuracao.Projetos.Where(p => caminhos.Contains(p.Caminho)).Select(p => p.FonteDaVersao).Distinct().ToArray();
        var atual = fontes.Length == 1 ? fontes[0] : null;
        var pedido = new PedidoDeFormulario(Textos.Ler("ProjetoFonteDaVersao"), Textos.Ler("ProjetoFonteDaVersaoDescricao"),
        [
            new CampoInformacao("projetos", Textos.Ler("ProjetoFonteDaVersaoProjetos"), [.. linhas.Select(l => l.Nome)]),
            new CampoTexto("arquivo", Textos.Ler("ProjetoFonteDaVersaoArquivo"), atual?.Arquivo ?? "", Dica: Textos.Ler("ProjetoFonteDaVersaoExemplos")),
            new CampoTexto("propriedade", Textos.Ler("ProjetoFonteDaVersaoPropriedade"), atual?.Propriedade ?? "",
                Dica: Textos.Ler("ProjetoFonteDaVersaoExemplosPropriedade")),
        ], "Salvar", Altura: 580);
        if (await _janelas.AbrirDialogoAsync(JanelaDeFormulario.Id, pedido) is not RespostaDeFormulario resposta) return;
        var arquivo = resposta.Texto("arquivo");
        if (arquivo.Length > 0 && !GitStation.Core.Estado.ArquivoDeVersao.Valido(arquivo))
        {
            await _dialogos.InformarAsync(Textos.Ler("ProjetoFonteDaVersaoArquivoInvalido"), Textos.Ler("ProjetoFonteDaVersaoInformeCaminho"));
            return;
        }
        await Salvar(_configuracao.Catalogo.DefinirFontesDaVersao(caminhos,
            arquivo.Length == 0 ? null : new(arquivo, resposta.Texto("propriedade"))));
    });
    async void AoAgrupar(object sender, RoutedEventArgs e) => await _acoes.Proteger(async () =>
    {
        var caminhos = Lista.SelectedItems.OfType<LinhaDeProjeto>().Select(l => l.Caminho).ToArray();
        if (caminhos.Length == 0) return;
        var (catalogo, nome) = ComGrupo(caminhos);
        if (nome == SemGrupo)
        {
            await _dialogos.InformarAsync(Textos.Ler("ProjetoEscolherGrupo"), Textos.Ler("ProjetoEscolherGrupoDescricao"));
            return;
        }

        if (await Salvar(catalogo)) AtualizarGrupos(nome);
    });

    (CatalogoDeProjetos Catalogo, string Nome) ComGrupo(IReadOnlyList<string> caminhos)
    {
        var catalogo = _configuracao.Catalogo;
        var nome = Grupos.Text.Trim();
        if (nome.Length == 0 || nome.Equals(SemGrupo, StringComparison.OrdinalIgnoreCase)) return (catalogo, SemGrupo);
        var nomeExistente = catalogo.Grupos.FirstOrDefault(g => g.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase))?.Nome;
        return (catalogo.AdicionarAoGrupo(nome, caminhos), nomeExistente ?? nome);
    }

    async void AoRemover(object sender, RoutedEventArgs e)
    {
        if (Lista.SelectedItems.Count != 1 || Lista.SelectedItem is not LinhaDeProjeto linha) return;
        bool Diferente(string caminho) => !caminho.Equals(linha.Caminho, StringComparison.OrdinalIgnoreCase);
        var catalogo = _configuracao.Catalogo;
        await Salvar(catalogo with
        {
            Repositorios = [.. catalogo.Repositorios.Where(Diferente)],
            Grupos = [.. catalogo.Grupos.Select(g => g with { Projetos = [.. g.Projetos.Where(Diferente)] })],
            PastasDeBusca = [.. catalogo.PastasDeBusca.Where(Diferente)],
            FontesDeVersao = catalogo.DefinirFonteDaVersao(linha.Caminho, null).FontesDeVersao,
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
