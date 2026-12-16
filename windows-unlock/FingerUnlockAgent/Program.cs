using System.ServiceProcess;

namespace FingerUnlockAgent;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--service", StringComparer.OrdinalIgnoreCase))
        {
            ServiceBase.Run(new UnlockWindowsService());
            return 0;
        }

        if (args.Contains("--install", StringComparer.OrdinalIgnoreCase))
        {
            var cfg = ConfigStore.Load();
            Console.WriteLine(InstallerHelper.InstallAll(cfg.Port));
            return 0;
        }

        if (args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine(InstallerHelper.UninstallAll());
            return 0;
        }

        var app = new System.Windows.Application
        {
            ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose
        };
        var window = new MainWindow();
        app.Run(window);
        return 0;
    }
}
