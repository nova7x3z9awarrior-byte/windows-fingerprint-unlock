using System.ServiceProcess;

namespace FingerUnlockAgent;

public sealed class UnlockWindowsService : ServiceBase
{
    private UnlockHttpServer? _server;

    public UnlockWindowsService()
    {
        ServiceName = InstallerHelper.ServiceName;
        CanStop = true;
        CanPauseAndContinue = false;
        AutoLog = true;
    }

    protected override void OnStart(string[] args)
    {
        var cfg = ConfigStore.Load();
        _server = new UnlockHttpServer(cfg.Port, msg =>
        {
            try
            {
                EventLog.WriteEntry(msg, System.Diagnostics.EventLogEntryType.Information);
            }
            catch
            {
                // Ignore event log failures
            }
        });
        _server.Start();
    }

    protected override void OnStop()
    {
        _server?.Stop();
        _server?.Dispose();
        _server = null;
    }
}
