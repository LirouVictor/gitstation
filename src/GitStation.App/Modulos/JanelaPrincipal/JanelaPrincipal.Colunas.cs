using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Colunas da grade que o usuário mostra ou esconde pelo botão direito no cabeçalho.</summary>
public partial class JanelaPrincipal
{
    /// <summary>
    /// Aplica o que o usuário escolheu no cabeçalho. Projeto nunca some. Pasta não é coluna: <see cref="PreferenciasDaJanela.MostrarPasta"/>
    /// mostra ou esconde a segunda linha da célula Projeto. Versão só aparece quando algum projeto tem de onde ler a versão. Toda mudança
    /// de visibilidade das colunas passa por aqui: um método à parte para uma coluna desfazia a escolha do usuário (ou era desfeito por este).
    /// </summary>
    void AtualizarColunas()
    {
        var valor = _preferencias.Valor;
        var ocultas = valor.ColunasOcultas ?? [];
        foreach (var coluna in Grade.Columns)
        {
            var id = PreferenciasDeColunas.GetId(coluna);
            if (id is "" or IdDaColunaProjeto) continue;
            var disponivel = id != IdDaColunaVersao || _modelo.Grade.TemFonteDeVersao;
            coluna.Visibility = disponivel && !ocultas.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
        }
        Resources["Grade.PastaNaLinha"] = valor.MostrarPasta ? Visibility.Visible : Visibility.Collapsed;
    }

    const string IdDaColunaProjeto = "projeto";
    const string IdDaColunaVersao = "versao";

    /// <summary>
    /// Botão direito no cabeçalho da grade: mostrar ou ocultar cada coluna (menos Projeto), na ordem em que aparecem, e por último a
    /// pasta embaixo do nome do projeto.
    /// </summary>
    void PreencherMenuDoCabecalho(System.Windows.Controls.ContextMenu menu)
    {
        menu.Items.Clear();
        var ocultas = _preferencias.Valor.ColunasOcultas ?? [];
        foreach (var coluna in Grade.Columns.OrderBy(c => c.DisplayIndex))
        {
            var id = PreferenciasDeColunas.GetId(coluna);
            if (id is "" or IdDaColunaProjeto || (id == IdDaColunaVersao && !_modelo.Grade.TemFonteDeVersao)) continue;
            var item = new Wpf.Ui.Controls.MenuItem
            {
                Header = coluna.Header,
                IsCheckable = true,
                StaysOpenOnClick = true,
                IsChecked = !ocultas.Contains(id),
            };
            item.Click += (_, _) =>
            {
                var mostrar = item.IsChecked;
                _preferencias.Alterar(p => p with
                {
                    ColunasOcultas = mostrar ? [.. (p.ColunasOcultas ?? []).Where(o => o != id)] : [.. (p.ColunasOcultas ?? []).Where(o => o != id).Append(id)],
                });
                AtualizarColunas();
            };
            menu.Items.Add(item);
        }

        var pasta = new Wpf.Ui.Controls.MenuItem
        {
            Header = Textos.Ler("Pasta"),
            IsCheckable = true,
            StaysOpenOnClick = true,
            IsChecked = _preferencias.Valor.MostrarPasta,
            ToolTip = Textos.Ler("GradePastaEmbaixoDoNome"),
        };
        pasta.Click += (_, _) =>
        {
            _preferencias.Alterar(p => p with { MostrarPasta = pasta.IsChecked });
            AtualizarColunas();
        };
        menu.Items.Add(pasta);
        menu.Items.Add(new System.Windows.Controls.Separator());
        var restaurar = Grade.LayoutDasColunas!.ItemParaRestaurar();
        restaurar.Click += (_, _) =>
        {
            _preferencias.Alterar(p => p with { ColunasOcultas = null, MostrarPasta = true });
            AtualizarColunas();
        };
        menu.Items.Add(restaurar);
        menu.Items.Add(Entrada(Textos.Ler("GradeRestaurarOrdem"), "ArrowUndo", _modelo.Grade.RestaurarOrdem));
    }
}
