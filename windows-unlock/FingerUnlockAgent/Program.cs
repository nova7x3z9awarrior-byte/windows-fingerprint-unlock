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

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
