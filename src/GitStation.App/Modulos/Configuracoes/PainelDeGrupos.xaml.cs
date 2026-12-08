using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GitStation.Core.Configuracoes;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Configuracoes;

public partial class PainelDeGrupos : UserControl
{
    sealed class Membro(Projeto projeto, bool marcado)
    {
        public Projeto Projeto { get; } = projeto;
        public bool Marcado { get; set; } = marcado;
        public bool Original { get; } = marcado;
    }

    readonly IConfiguracaoDeProjetos _projetos;
    readonly ServicoDeConfiguracoes _configuracoes;
    readonly IServicoDeDialogos _dialogos;
    List<Membro> _membros = [];
    GrupoDeProjetos? _grupo;
    bool _novo;
    bool _carregando;
    bool _ocupado;

    public PainelDeGrupos(IConfiguracaoDeProjetos projetos, ServicoDeConfiguracoes configuracoes, IServicoDeDialogos dialogos)
    {
        (_projetos, _configuracoes, _dialogos) = (projetos, configuracoes, dialogos);
        InitializeComponent();
    }

    public bool TemEdicaoPendente => _novo || (_grupo is not null &&
        (Nome.Text.Trim() != _grupo.Nome || _membros.Any(m => m.Marcado != m.Original)));

    public bool Ocupado => _ocupado;

    public void AvisarEdicaoPendente() => Mensagem.Text = Textos.Ler("GruposSalveOuCancele");

    public void Atualizar()
    {
        if (!TemEdicaoPendente) Recarregar(_grupo?.Id);
    }

    void Recarregar(string? id)
    {
        _carregando = true;
        // Na ordem do catálogo, a mesma da lateral e da grade agrupada (o usuário reordena arrastando na lateral).
        Grupos.ItemsSource = _projetos.Catalogo.Grupos.ToArray();
        Grupos.SelectedItem = _projetos.Catalogo.Grupos.FirstOrDefault(g => g.Id == id);
        if (Grupos.SelectedItem is null && Grupos.Items.Count > 0) Grupos.SelectedIndex = 0;
        _carregando = false;
        Mostrar(Grupos.SelectedItem as GrupoDeProjetos);
    }

    void Mostrar(GrupoDeProjetos? grupo, bool novo = false)
    {
        _carregando = true;
        (_grupo, _novo) = (grupo, novo);
        Editor.Visibility = grupo is not null || novo ? Visibility.Visible : Visibility.Collapsed;
        Vazio.Visibility = Editor.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        Nome.Text = grupo?.Nome ?? "";
        _membros = _projetos.Projetos.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new Membro(p, grupo is not null && p.Grupos.Contains(grupo.Id))).ToList();
        Membros.ItemsSource = _membros;
        Busca.Text = "";
        Mensagem.Text = "";
        _carregando = false;
        AtualizarBotoes();
    }

    void AoSelecionar(object sender, SelectionChangedEventArgs e)
    {
        if (!_carregando) Mostrar(Grupos.SelectedItem as GrupoDeProjetos);
    }

    void AoNovo(object sender, RoutedEventArgs e)
    {
        Mostrar(null, novo: true);
        Nome.Focus();
    }

    void AoCancelar(object sender, RoutedEventArgs e) => Mostrar(Grupos.SelectedItem as GrupoDeProjetos);

    void AoEditar(object sender, RoutedEventArgs e)
    {
        if (_carregando) return;
        Mensagem.Text = "";
        AtualizarBotoes();
    }

    void AoBuscar(object sender, TextChangedEventArgs e)
    {
        if (Membros.ItemsSource is null) return;
        var termo = Busca.Text.Trim();
        CollectionViewSource.GetDefaultView(Membros.ItemsSource).Filter = obj => obj is Membro membro &&
            (membro.Projeto.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase) || membro.Projeto.Caminho.Contains(termo, StringComparison.OrdinalIgnoreCase));
    }

    void AtualizarBotoes()
    {
        var editando = TemEdicaoPendente;
        Novo.IsEnabled = Grupos.IsEnabled = !_ocupado && !editando;
        Salvar.IsEnabled = !_ocupado && editando && Nome.Text.Trim().Length > 0;
        Cancelar.IsEnabled = !_ocupado && editando;
        Excluir.IsEnabled = !_ocupado && !editando && _grupo is not null;
        Total.Text = Textos.Formatar("GruposTotal", _membros.Count(m => m.Marcado), _membros.Count);
    }

    /// <summary>Os grupos especiais da lateral, em qualquer idioma da interface: um grupo com esse nome confundiria a lista.</summary>
    static bool NomeReservado(string nome) => IdiomasDaInterface.Disponiveis.Any(idioma =>
        nome.Equals(Core.Localizacao.Mensagens.LerEm("GrupoSemGrupo", idioma.Cultura), StringComparison.OrdinalIgnoreCase)
        || nome.Equals(Textos.LerEm("GrupoTodosOsProjetos", idioma.Cultura), StringComparison.OrdinalIgnoreCase));

    void AoSalvar(object sender, RoutedEventArgs e)
    {
        var nome = Nome.Text.Trim();
        if (NomeReservado(nome))
        {
            Mensagem.Text = Textos.Ler("GruposNomeReservado");
            return;
        }
        var id = _grupo?.Id ?? Guid.NewGuid().ToString("N");
        var catalogo = _projetos.Catalogo.EditarGrupo(id, nome, [.. _membros.Select(m => m.Projeto)],
            [.. _membros.Where(m => m.Marcado).Select(m => m.Projeto.Caminho)]);
        var resultado = _projetos.Salvar(catalogo);
        if (!resultado.EhOk) Mensagem.Text = resultado.Erro.ToString();
        else
        {
            Recarregar(id);
            Mensagem.Text = Textos.Ler("GruposSalvo");
        }
    }

    async void AoExcluir(object sender, RoutedEventArgs e)
    {
        if (_grupo is not { } grupo || TemEdicaoPendente || _ocupado) return;
        if (_configuracoes.Atual.RegraDeCheckout is { Ligada: true } regra && regra.UsaGrupo(grupo.Id))
        {
            Mensagem.Text = Textos.Ler("GruposDestinoDeRegra");
            return;
        }
        _ocupado = true;
        AtualizarBotoes();
        try
        {
            if (!await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("GruposExcluir"), Textos.Formatar("GruposExcluirTexto", grupo.Nome), []))) return;
            var resultado = _projetos.Salvar(_projetos.Catalogo.ExcluirGrupo(grupo.Id));
            if (resultado.EhOk) Recarregar(null);
            else Mensagem.Text = resultado.Erro.ToString();
        }
        finally
        {
            _ocupado = false;
            AtualizarBotoes();
        }
    }
}
