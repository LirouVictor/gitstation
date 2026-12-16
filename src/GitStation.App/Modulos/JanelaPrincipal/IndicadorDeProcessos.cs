using GitStation.App.Localizacao;
using GitStation.App.Tema;
using GitStation.Core.Estado;

namespace GitStation.App.Modulos.JanelaPrincipal;

public enum EstadoDosProcessos { Livre, Executando, Pendente, Conflito }

public sealed record IndicadorDeProcessos(EstadoDosProcessos Estado, int Quantidade, string Dica)
{
    public bool Pulsar => Estado == EstadoDosProcessos.Executando && !Animacao.Reduzir;

    public string Contador => Quantidade > 99 ? "99+" : Quantidade.ToString(System.Globalization.CultureInfo.CurrentCulture);

    internal static IndicadorDeProcessos Criar(IEnumerable<EstadoDoProjeto> projetos, string andamento, bool fetch, bool lendo)
    {
        var linhas = new List<string>();
        if (andamento.Length > 0) linhas.Add(andamento);
        if (fetch) linhas.Add(Textos.Ler("FetchAutomaticoConsultando"));
        if (lendo) linhas.Add(Textos.Ler("AtualizandoSituacao"));
        var executando = linhas.Count > 0;

        var conflitos = new List<string>();
        var pendencias = new List<string>();
        foreach (var projeto in projetos)
        {
            var detalhe = projeto.Falha.Length > 0 ? projeto.Falha : projeto.Operacao;
            var nome = projeto.Projeto.Nome;
            if (projeto.Conflitos > 0)
                conflitos.Add(detalhe.Length > 0 ? $"{nome} · {detalhe}" : nome);
            else if (detalhe.Length > 0)
                pendencias.Add($"{nome} · {detalhe}");
        }

        Adicionar(linhas, "ProcessosComConflito", conflitos);
        Adicionar(linhas, "ProcessosPendentes", pendencias);
        if (linhas.Count == 0) linhas.Add(Textos.Ler("GradeSemProcessos"));
        var dica = string.Join(Environment.NewLine, linhas);
        if (conflitos.Count > 0) return new(EstadoDosProcessos.Conflito, conflitos.Count, dica);
        if (pendencias.Count > 0) return new(EstadoDosProcessos.Pendente, pendencias.Count, dica);
        return new(executando ? EstadoDosProcessos.Executando : EstadoDosProcessos.Livre, 0, dica);
    }

    static void Adicionar(List<string> linhas, string chave, List<string> nomes)
    {
        const int limite = 4;
        if (nomes.Count == 0) return;
        linhas.Add(Textos.Formatar(chave, nomes.Count));
        linhas.AddRange(nomes.Take(limite).Select(nome => $"  • {nome}"));
        if (nomes.Count > limite) linhas.Add(Textos.Formatar("DiffArquivosDemais", nomes.Count - limite));
    }
}
