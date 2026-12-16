using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace FingerUnlockAgent;

public sealed class PairedDevice
{
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = "Mobile Phone";
    public string EncryptedSecretBase64 { get; set; } = string.Empty;
    public DateTime PairedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class AgentConfig
{
    public int Port { get; set; } = 59421;
    public string Domain { get; set; } = ".";
    public string Username { get; set; } = string.Empty;
    public string EncryptedPasswordBase64 { get; set; } = string.Empty;
    public List<PairedDevice> Devices { get; set; } = new();
}

public static class ConfigStore
{
    private static readonly string ConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FingerUnlock");
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FingerUnlock-DPAPI-Entropy-v1");

    public static string GetConfigDirectory() => ConfigDir;
    public static string GetConfigPath() => ConfigPath;

    public static void EnsureSecureDirectory()
    {
        var dirInfo = Directory.CreateDirectory(ConfigDir);
        try
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

            security.AddAccessRule(new FileSystemAccessRule(
                systemSid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            security.AddAccessRule(new FileSystemAccessRule(
                adminsSid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            dirInfo.SetAccessControl(security);
        }
        catch
        {
            // Non-admin preview fallback
        }
    }

    public static AgentConfig Load()
    {
        if (!File.Exists(ConfigPath))
        {
            return new AgentConfig();
        }

        string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
        return JsonSerializer.Deserialize<AgentConfig>(json) ?? new AgentConfig();
    }

    public static void Save(AgentConfig config)
    {
        EnsureSecureDirectory();
        var options = new JsonSerializerOptions { WriteIndented = true };
        string json = JsonSerializer.Serialize(config, options);
        File.WriteAllText(ConfigPath, json, Encoding.UTF8);
    }

    public static string ProtectString(string plainText)
    {
        byte[] raw = Encoding.UTF8.GetBytes(plainText);
        try
        {
            byte[] encrypted = ProtectedData.Protect(raw, Entropy, DataProtectionScope.LocalMachine);
            return Convert.ToBase64String(encrypted);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    public static string UnprotectString(string encryptedBase64)
    {
        if (string.IsNullOrWhiteSpace(encryptedBase64))
        {
            return string.Empty;
        }
        byte[] encrypted = Convert.FromBase64String(encryptedBase64);
        byte[] raw = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.LocalMachine);
        try
        {
            return Encoding.UTF8.GetString(raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }
}
