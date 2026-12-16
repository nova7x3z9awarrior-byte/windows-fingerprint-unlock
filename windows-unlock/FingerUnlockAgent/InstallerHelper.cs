using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace FingerUnlockAgent;

public static class InstallerHelper
{
    public const string ProviderGuid = "{A7F3C2B1-9E4D-4B8A-9C12-7E5D1A2B3C4D}";
    public const string ServiceName = "FingerUnlockService";
    public const string DllFileName = "FingerUnlockProvider.dll";
    public const string InstallDir = @"C:\Program Files\FingerUnlock";

    private const int LOGON32_LOGON_INTERACTIVE = 2;
    private const int LOGON32_PROVIDER_DEFAULT = 0;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUserW(
        string lpszUsername,
        string? lpszDomain,
        string lpszPassword,
        int dwLogonType,
        int dwLogonProvider,
        out IntPtr phToken);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool IsProviderDllInSystem32()
    {
        string system32Dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), DllFileName);
        return File.Exists(system32Dll);
    }

    public static bool IsProviderRegisteredInRegistry()
    {
        try
        {
            using var cpKey = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{ProviderGuid}");
            using var clsidKey = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Classes\CLSID\{ProviderGuid}\InprocServer32");
            return cpKey != null && clsidKey != null;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsPortListening(int port)
    {
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners()
                .Any(ep => ep.Port == port);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsFirewallRulePresent()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "advfirewall firewall show rule name=\"FingerUnlock Agent\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return false;
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool VerifyWindowsCredentials(string domain, string username, string password, out string errorMessage)
    {
        string? targetDomain = string.IsNullOrWhiteSpace(domain) || domain.Trim() == "." ? "." : domain.Trim();
        if (LogonUserW(username.Trim(), targetDomain, password, LOGON32_LOGON_INTERACTIVE, LOGON32_PROVIDER_DEFAULT, out IntPtr token))
        {
            CloseHandle(token);
            errorMessage = string.Empty;
            return true;
        }

        int err = Marshal.GetLastWin32Error();
        errorMessage = new Win32Exception(err).Message;
        return false;
    }

    public static void RestartAsAdministrator()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath)) return;

        Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = true,
            Verb = "runas"
        });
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

        Directory.CreateDirectory(InstallDir);

        string currentExe = Environment.ProcessPath ?? Path.Combine(appDir, "FingerUnlockAgent.exe");
        string installedExe = Path.Combine(InstallDir, "FingerUnlockAgent.exe");
        string installedDll = Path.Combine(InstallDir, DllFileName);

        RunProcess("sc.exe", $"stop {ServiceName}", ignoreExit: true);
        RunProcess("sc.exe", $"delete {ServiceName}", ignoreExit: true);
        Thread.Sleep(500);

        if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(installedExe), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(currentExe, installedExe, overwrite: true);
        }
        if (!string.Equals(Path.GetFullPath(sourceDll), Path.GetFullPath(installedDll), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourceDll, installedDll, overwrite: true);
        }

        string system32Dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), DllFileName);
        File.Copy(installedDll, system32Dll, overwrite: true);

        using (var clsidKey = Registry.LocalMachine.CreateSubKey($@"SOFTWARE\Classes\CLSID\{ProviderGuid}"))
        {
            clsidKey.SetValue(null, "FingerUnlock Credential Provider");
            using var inprocKey = clsidKey.CreateSubKey("InprocServer32");
            inprocKey.SetValue(null, system32Dll);
            inprocKey.SetValue("ThreadingModel", "Apartment");
        }

        using (var cpKey = Registry.LocalMachine.CreateSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{ProviderGuid}"))
        {
            cpKey.SetValue(null, "FingerUnlock Credential Provider");
        }

        RunProcess("sc.exe", $@"create {ServiceName} binPath= ""\""{installedExe}\"" --service"" start= auto DisplayName= ""FingerUnlock Mobile Service""");
        RunProcess("sc.exe", $@"description {ServiceName} ""Receives authenticated mobile fingerprint unlock signals over LAN Wi-Fi.""");
        RunProcess("sc.exe", $"failure {ServiceName} reset= 86400 actions= restart/5000/restart/5000/restart/5000", ignoreExit: true);
        RunProcess("sc.exe", $"start {ServiceName}");

        RunProcess("netsh", "advfirewall firewall delete rule name=\"FingerUnlock Agent\"", ignoreExit: true);
        RunProcess("netsh", $"advfirewall firewall add rule name=\"FingerUnlock Agent\" dir=in action=allow protocol=TCP localport={port} profile=private");

        return $"Installed to {InstallDir}, registered Credential Provider DLL, started Windows Service, and opened Firewall port {port}.";
    }

    public static void StartService()
    {
        if (!IsAdministrator()) throw new UnauthorizedAccessException("Administrator privileges required.");
        using var sc = new ServiceController(ServiceName);
        if (sc.Status != ServiceControllerStatus.Running && sc.Status != ServiceControllerStatus.StartPending)
        {
            sc.Start();
            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
        }
    }

    public static void StopService()
    {
        if (!IsAdministrator()) throw new UnauthorizedAccessException("Administrator privileges required.");
        using var sc = new ServiceController(ServiceName);
        if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
        {
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
        }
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
