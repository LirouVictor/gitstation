using System.Globalization;
using System.Text.Json;
using System.Windows.Controls;
using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Blame no Monaco (<c>Monaco/blame.js</c>): o código com a sintaxe, o tema e a fonte do editor e, à esquerda, um bloco por trecho
/// de commit (hash, autor, data relativa e a cor da idade). O clique num bloco volta como <see cref="PediuCommit"/>.
/// </summary>
public partial class PainelBlameMonaco : UserControl
{
    PonteMonaco? _ponte;
    ServicoDoTemaDoEditor? _temaDoEditor;
    int _carga;

    public PainelBlameMonaco()
    {
        InitializeComponent();
        Unloaded += (_, _) => _ponte?.Fechar();
    }

    /// <summary>Hash e caminho do arquivo no commit do bloco clicado; <c>true</c> com Ctrl (o commit inteiro).</summary>
    internal event Action<string, string, bool>? PediuCommit;

    /// <summary>A coluna foi desenhada (quantidade de blocos): a janela tira o "Carregando".</summary>
    internal event Action<int>? Carregou;

    internal void LigarTemaDoEditor(ServicoDoTemaDoEditor? tema) => _temaDoEditor = tema;

    PonteMonaco Ponte => _ponte ??= CriarPonte();

    PonteMonaco CriarPonte()
    {
        var ponte = new PonteMonaco(Area, Estado, this) { TemaDoEditor = _temaDoEditor };
        ponte.Recebeu += AoReceber;
        return ponte;
    }

    /// <summary>Abre o WebView (uma vez). Falso sem WebView2 Runtime.</summary>
    internal Task<bool> IniciarAsync() => Ponte.IniciarAsync();

    internal Task<string> AvaliarAsync(string script) => Ponte.AvaliarAsync(script);

    internal void Focar() => Ponte.Focar();

    internal void BuscarNoConteudo() => _ponte?.BuscarNoConteudo();

    internal void Mostrar(BlameDoArquivo blame, string texto, int linha = 0, DateTimeOffset? agora = null) =>
        Ponte.Enviar("blame", Mensagem(blame, texto, agora ?? DateTimeOffset.Now, ++_carga, linha));

    /// <summary>O que vai para o <c>blame.js</c>: os commits uma vez só e os blocos apontando para eles.</summary>
    internal static object Mensagem(BlameDoArquivo blame, string texto, DateTimeOffset agora, int carga = 0, int linha = 0)
    {
        var idades = blame.Idades();
        var commits = blame.Blocos.Select(b => b.Commit).DistinctBy(c => (c.Hash, c.Caminho)).ToList();
        var indice = commits.Select((c, i) => (c, i)).ToDictionary(x => (x.c.Hash, x.c.Caminho), x => x.i);
        return new
        {
            carga,
            caminho = blame.Caminho,
            texto,
            linha,
            commits = commits.Select(c => new
            {
                hash = c.Hash,
                curto = c.Hash[..Math.Min(7, c.Hash.Length)],
                autor = c.Autor,
                email = c.Email,
                data = c.Data.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                relativa = DataRelativa.Texto(c.Data, agora),
                mensagem = blame.Mensagem(c),
                idade = Math.Round(idades.GetValueOrDefault(c.Hash), 3),
                caminho = c.Caminho,
            }),
            blocos = blame.Blocos.Select(b => new { i = b.Inicio, f = b.Fim, c = indice[(b.Commit.Hash, b.Commit.Caminho)] }),
        };
    }

    /// <summary>Texto do arquivo para o editor: a codificação detectada (UTF-8 ou Windows-1252); nulo se for binário.</summary>
    internal static string? TextoDoArquivo(byte[] conteudo) =>
        Codificacoes.Binario(conteudo) ? null : Codificacoes.Texto(conteudo, Codificacoes.Detectar(conteudo));

    void AoReceber(string tipo, JsonElement m)
    {
        if (tipo == "blameCommit")
            PediuCommit?.Invoke(m.GetProperty("hash").GetString() ?? "", m.GetProperty("caminho").GetString() ?? "", m.GetProperty("todos").GetBoolean());
        else if (tipo == "blameCarregado") Carregou?.Invoke(m.GetProperty("blocos").GetInt32());
    }
}
