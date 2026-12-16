using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace FingerUnlockAgent;

public static class InstallerHelper
{
    public const string ProviderGuid = "{A7F3C2B1-9E4D-4B8A-9C12-7E5D1A2B3C4D}";
    public const string ServiceName = "FingerUnlockService";
    public const string DllFileName = "FingerUnlockProvider.dll";

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static string InstallAll(int port)
    {
        if (!IsAdministrator())
        {
            throw new UnauthorizedAccessException("Administrator privileges are required to register the Credential Provider and Windows Service.");
        }

        string appDir = AppContext.BaseDirectory;
        string sourceDll = Path.Combine(appDir, DllFileName);
        if (!File.Exists(sourceDll))
        {
            throw new FileNotFoundException($"Could not find {DllFileName} next to FingerUnlockAgent.exe.", sourceDll);
        }

        string system32Dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), DllFileName);
        File.Copy(sourceDll, system32Dll, overwrite: true);

        // Register COM CLSID
        using (var clsidKey = Registry.LocalMachine.CreateSubKey($@"SOFTWARE\Classes\CLSID\{ProviderGuid}"))
        {
            clsidKey.SetValue(null, "FingerUnlock Credential Provider");
            using var inprocKey = clsidKey.CreateSubKey("InprocServer32");
            inprocKey.SetValue(null, system32Dll);
            inprocKey.SetValue("ThreadingModel", "Apartment");
        }

        // Register Windows Credential Provider
        using (var cpKey = Registry.LocalMachine.CreateSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{ProviderGuid}"))
        {
            cpKey.SetValue(null, "FingerUnlock Credential Provider");
        }

        // Install / Start Windows Service
        string exePath = Environment.ProcessPath ?? Path.Combine(appDir, "FingerUnlockAgent.exe");
        RunProcess("sc.exe", $"stop {ServiceName}", ignoreExit: true);
        RunProcess("sc.exe", $"delete {ServiceName}", ignoreExit: true);
        Thread.Sleep(500);

        RunProcess("sc.exe", $"create {ServiceName} binPath= \"\\\"{exePath}\\\" --service\" start= auto DisplayName= \"FingerUnlock Mobile Service\"");
        RunProcess("sc.exe", $"description {ServiceName} \"Receives authenticated mobile fingerprint unlock signals over LAN Wi-Fi.\"");
        RunProcess("sc.exe", $"start {ServiceName}");

        // Open Windows Firewall on Private networks
        RunProcess("netsh", "advfirewall firewall delete rule name=\"FingerUnlock Agent\"", ignoreExit: true);
        RunProcess("netsh", $"advfirewall firewall add rule name=\"FingerUnlock Agent\" dir=in action=allow protocol=TCP localport={port} profile=private");

        return "Credential Provider DLL registered, Windows Service started, and Firewall rule added.";
    }

    public static string UninstallAll()
    {
        if (!IsAdministrator())
        {
            throw new UnauthorizedAccessException("Administrator privileges are required to uninstall.");
        }

        RunProcess("sc.exe", $"stop {ServiceName}", ignoreExit: true);
        RunProcess("sc.exe", $"delete {ServiceName}", ignoreExit: true);
        RunProcess("netsh", "advfirewall firewall delete rule name=\"FingerUnlock Agent\"", ignoreExit: true);

        Registry.LocalMachine.DeleteSubKeyTree($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{ProviderGuid}", throwOnMissingSubKey: false);
        Registry.LocalMachine.DeleteSubKeyTree($@"SOFTWARE\Classes\CLSID\{ProviderGuid}", throwOnMissingSubKey: false);

        return "FingerUnlock service and Credential Provider unregistered.";
    }

    public static string GetServiceStatus()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            return sc.Status.ToString();
        }
        catch
        {
            return "Not Installed";
        }
    }

    private static void RunProcess(string fileName, string args, bool ignoreExit = false)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {fileName}");
        proc.WaitForExit(10000);
        if (!ignoreExit && proc.ExitCode != 0)
        {
            string err = proc.StandardError.ReadToEnd();
            string stdout = proc.StandardOutput.ReadToEnd();
            throw new InvalidOperationException($"{fileName} {args} failed ({proc.ExitCode}): {err} {stdout}");
        }
    }
}
