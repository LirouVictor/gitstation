using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Como a linha do projeto aparece na grade (ícone da célula Projeto); a lateral soma por grupo.</summary>
public enum SaudeDoProjeto { Desconhecida, Limpo, Alterado, Atencao }

/// <summary>Contagem de limpos, alterados e que pedem atenção, para a barra de saúde de um grupo.</summary>
public readonly record struct SaudeDoGrupo(int Limpos, int Alterados, int Atencao)
{
    public int Lidos => Limpos + Alterados + Atencao;

    /// <summary>Projetos ainda sem situação lida não entram: com nenhum lido, a barra fica neutra.</summary>
    public static SaudeDoGrupo Contar(IEnumerable<Projeto> doGrupo, IReadOnlyDictionary<string, SaudeDoProjeto> saude)
    {
        var (limpos, alterados, atencao) = (0, 0, 0);
        foreach (var projeto in doGrupo)
            switch (saude.GetValueOrDefault(projeto.Caminho))
            {
                case SaudeDoProjeto.Limpo: limpos++; break;
                case SaudeDoProjeto.Alterado: alterados++; break;
                case SaudeDoProjeto.Atencao: atencao++; break;
            }

        return new(limpos, alterados, atencao);
    }
}
