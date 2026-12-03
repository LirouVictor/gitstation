using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GitStation.Core;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public partial class JanelaBuscaDeAlteracoes
{
    bool FiltrarBranches => Escopo.SelectedIndex == 2;
    bool FiltrarIntervalo => Periodo.SelectedIndex == 3;

    void AoMudarFiltro(object sender, RoutedEventArgs e)
    {
        if (FiltroDeDatas is null) return;
        FiltroDeBranch.Visibility = FiltrarBranches ? Visibility.Visible : Visibility.Collapsed;
        FiltroDeDatas.Visibility = FiltrarIntervalo ? Visibility.Visible : Visibility.Collapsed;
    }

    internal Resultado<FiltroDeAlteracoes> ObterFiltro()
    {
        var branch = FiltrarBranches ? NomeDaBranch.Text.Trim() : null;
        if (branch is "") return Resultado.Falha<FiltroDeAlteracoes>("Informe um trecho do nome da branch.");

        DateTimeOffset? desde = Periodo.SelectedIndex switch
        {
            0 => _relogio.GetUtcNow().AddDays(-90),
            1 => _relogio.GetUtcNow().AddYears(-1),
            _ => null,
        };
        DateTimeOffset? ate = null;
        if (FiltrarIntervalo)
        {
            if (!LerData(DataInicial, out var de) || !LerData(DataFinal, out var final))
                return Resultado.Falha<FiltroDeAlteracoes>("Informe uma data válida em De ou Até.");
            if (de is null && final is null)
                return Resultado.Falha<FiltroDeAlteracoes>("Informe pelo menos uma das datas do intervalo.");
            if (de > final)
                return Resultado.Falha<FiltroDeAlteracoes>("A data inicial precisa ser anterior ou igual à data final.");
            desde = de is { } inicio ? ComFuso(inicio, _relogio.LocalTimeZone) : null;
            ate = final is { } fim ? ComFuso(fim.AddHours(23).AddMinutes(59).AddSeconds(59), _relogio.LocalTimeZone) : null;
        }
        return Resultado.Ok(new FiltroDeAlteracoes(Arquivo.Text, Texto.Text.Trim(), desde, Escopo.SelectedIndex == 1, ate, branch, FiltrarIntervalo));
    }

    static DateTimeOffset ComFuso(DateTime data, TimeZoneInfo fuso) => new(data, fuso.GetUtcOffset(data));

    static bool LerData(DatePicker campo, out DateTime? data)
    {
        data = null;
        if (campo.SelectedDate is { } selecionada)
        {
            data = DateTime.SpecifyKind(selecionada.Date, DateTimeKind.Unspecified);
            return true;
        }
        if (string.IsNullOrWhiteSpace(campo.Text)) return true;
        if (!DateTime.TryParse(campo.Text, campo.Language.GetSpecificCulture(), DateTimeStyles.None, out var dia)) return false;
        data = DateTime.SpecifyKind(dia.Date, DateTimeKind.Unspecified);
        return true;
    }
}
