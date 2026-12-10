using System.Windows;
using WinTechOptimizer.Services;

namespace WinTechOptimizer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        SystemCommandHelper.Backup = BackupService.Instance;

        // Support CLI silent mode: WinTechOptimizer.exe --apply profile.json
        for (int i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i].Equals("--apply", StringComparison.OrdinalIgnoreCase))
            {
                var exitCode = ProfileService.RunCliSilent(e.Args[i + 1]);
                Shutdown(exitCode);
                return;
            }
        }

        base.OnStartup(e);
        var window = new MainWindow();
        window.Show();
    }
}
