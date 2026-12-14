namespace GitStation.Core.Interacao;

public enum FaseDoProjeto { Iniciou, Terminou }

/// <summary>Um passo do lote: <c>Indice</c> começa em 1; <c>Situacao</c> só vem preenchida em <c>Terminou</c>.</summary>
public sealed record EventoDeProgresso(
    FaseDoProjeto Fase, int Indice, int Total, string Projeto, Situacao? Situacao = null, string? Mensagem = null);

public interface IProgresso
{
    void Relatar(EventoDeProgresso evento);

    /// <summary>
    /// Lote em paralelo: junta no log do lote as linhas escritas durante o projeto (que chegam intercaladas com as dos
    /// outros) e as grava em bloco quando ele termina. Nulo quando não há o que agrupar.
    /// </summary>
    IDisposable? AgruparProjeto(string projeto) => null;
}

/// <summary>Descarta o progresso (testes e execuções sem tela).</summary>
public sealed class ProgressoNulo : IProgresso
{
    public void Relatar(EventoDeProgresso evento) { }
}

/// <summary>O que vai acontecer, mostrado antes de confirmar.</summary>
public sealed record Previa(string Titulo, string Mensagem, IReadOnlyList<string> Detalhes)
{
    /// <summary>Apaga, reescreve ou abandona algo: o botão de confirmar aparece em vermelho.</summary>
    public bool Destrutiva { get; init; }

    /// <summary>Texto do botão de confirmar quando a pergunta é uma escolha ("Usar a do origin"); nulo, o padrão.</summary>
    public string? Confirmar { get; init; }

    /// <summary>Texto do botão de recusar; nulo, "Cancelar".</summary>
    public string? Recusar { get; init; }

    /// <summary>Caixa de marcar opcional, desmarcada ao abrir; quem pergunta lê <see cref="OpcaoDaPrevia.Marcada"/> depois de confirmar.</summary>
    public OpcaoDaPrevia? Opcao { get; init; }
}

/// <summary>
/// Opção da confirmação ("Remover também…"). <see cref="Obrigatoria"/>: sem ela marcada não há o que confirmar, e o botão de
/// confirmar só habilita ao marcar.
/// </summary>
public sealed class OpcaoDaPrevia(string texto, bool obrigatoria = false)
{
    public string Texto { get; } = texto;

    public bool Obrigatoria { get; } = obrigatoria;

    public bool Marcada { get; set; }
}

/// <summary>Único caminho para caixas de diálogo: nada de <c>MessageBox</c> direto.</summary>
public interface IServicoDeDialogos
{
    Task<bool> ConfirmarAsync(Previa previa);

    Task InformarAsync(string titulo, string mensagem);

    Task MostrarErroAsync(Erro erro);

    Task MostrarResumoAsync(IResumoDoLote resumo);
}

/// <summary>
/// Abre janelas pelo id que cada módulo registra, para o Core não conhecer tipos de WPF.
/// </summary>
public interface IServicoDeJanelas
{
    void Abrir(string janelaId, object? parametro = null);

    /// <summary>Abre como diálogo modal e devolve o que a janela entregar ao fechar (nulo se cancelada).</summary>
    Task<object?> AbrirDialogoAsync(string janelaId, object? parametro = null);

    void Fechar(string janelaId);
}
