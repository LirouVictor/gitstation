using GitStation.App.Inicializacao;
using Velopack;

namespace GitStation.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Depois de instalar ou atualizar, o Explorer relê o ícone (senão a barra de tarefas fica com o da versão anterior).
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => IconeNoShell.Atualizar())
            .OnAfterUpdateFastCallback(_ => IconeNoShell.Atualizar())
            .OnFirstRun(_ => IconeNoShell.Atualizar())
            .Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
