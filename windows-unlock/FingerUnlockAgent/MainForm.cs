using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using QRCoder;

namespace FingerUnlockAgent;

public sealed class MainForm : Form
{
    private readonly TextBox _txtDomain = new() { Text = ".", Width = 120 };
    private readonly TextBox _txtUsername = new() { Width = 220 };
    private readonly TextBox _txtPassword = new() { UseSystemPasswordChar = true, Width = 220 };
    private readonly NumericUpDown _numPort = new() { Minimum = 1024, Maximum = 65535, Value = 59421, Width = 100 };
    private readonly TextBox _txtDeviceName = new() { Text = "My Android Phone", Width = 220 };
    private readonly PictureBox _qrBox = new() { Width = 240, Height = 240, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _txtPairingJson = new() { Multiline = true, ReadOnly = true, Height = 86, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f) };
    private readonly Label _lblStatus = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    private readonly ListBox _lstDevices = new() { Height = 90 };
    private readonly TextBox _txtLog = new() { Multiline = true, ReadOnly = true, Height = 100, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f) };

    public MainForm()
    {
        Text = "FingerUnlock Agent — PC Setup & Mobile Pairing";
        Width = 760;
        Height = 640;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();
        LoadSavedConfig();
        RefreshStatus();
    }

    private void BuildLayout()
    {
        var leftPanel = new Panel { Left = 16, Top = 16, Width = 420, Height = 570 };
        int y = 0;

        leftPanel.Controls.Add(new Label { Text = "1. Windows Account (Encrypted via DPAPI)", Left = 0, Top = y, AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) });
        y += 26;

        leftPanel.Controls.Add(new Label { Text = "Domain (. for local):", Left = 0, Top = y + 3, Width = 130 });
        _txtDomain.Left = 140; _txtDomain.Top = y;
        leftPanel.Controls.Add(_txtDomain);
        y += 30;

        leftPanel.Controls.Add(new Label { Text = "Windows Username:", Left = 0, Top = y + 3, Width = 130 });
        _txtUsername.Left = 140; _txtUsername.Top = y;
        _txtUsername.Text = Environment.UserName;
        leftPanel.Controls.Add(_txtUsername);
        y += 30;

        leftPanel.Controls.Add(new Label { Text = "Windows Password:", Left = 0, Top = y + 3, Width = 130 });
        _txtPassword.Left = 140; _txtPassword.Top = y;
        leftPanel.Controls.Add(_txtPassword);
        y += 30;

        leftPanel.Controls.Add(new Label { Text = "Wi-Fi Listen Port:", Left = 0, Top = y + 3, Width = 130 });
        _numPort.Left = 140; _numPort.Top = y;
        leftPanel.Controls.Add(_numPort);
        y += 36;

        var btnSaveCreds = new Button { Text = "Save Credentials Securely", Left = 0, Top = y, Width = 190, Height = 32 };
        btnSaveCreds.Click += (_, _) => SaveCredentials();
        leftPanel.Controls.Add(btnSaveCreds);

        var btnInstall = new Button { Text = "Install Service & Unlock DLL", Left = 200, Top = y, Width = 210, Height = 32 };
        btnInstall.Click += (_, _) => InstallProviderAndService();
        leftPanel.Controls.Add(btnInstall);
        y += 46;

        leftPanel.Controls.Add(new Label { Text = "2. Pair Mobile Device", Left = 0, Top = y, AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) });
        y += 26;

        leftPanel.Controls.Add(new Label { Text = "Phone Name:", Left = 0, Top = y + 3, Width = 100 });
        _txtDeviceName.Left = 105; _txtDeviceName.Top = y;
        leftPanel.Controls.Add(_txtDeviceName);

        var btnPair = new Button { Text = "Generate QR", Left = 332, Top = y - 1, Width = 85, Height = 26 };
        btnPair.Click += (_, _) => GenerateNewDeviceQr();
        leftPanel.Controls.Add(btnPair);
        y += 32;

        leftPanel.Controls.Add(new Label { Text = "Paired Devices:", Left = 0, Top = y, AutoSize = true });
        y += 20;
        _lstDevices.Left = 0; _lstDevices.Top = y; _lstDevices.Width = 310;
        leftPanel.Controls.Add(_lstDevices);

        var btnRevoke = new Button { Text = "Revoke", Left = 320, Top = y, Width = 95, Height = 30 };
        btnRevoke.Click += (_, _) => RevokeSelectedDevice();
        leftPanel.Controls.Add(btnRevoke);
        y += 102;

        _lblStatus.Left = 0; _lblStatus.Top = y;
        leftPanel.Controls.Add(_lblStatus);
        y += 26;

        _txtLog.Left = 0; _txtLog.Top = y; _txtLog.Width = 415;
        leftPanel.Controls.Add(_txtLog);

        // Right column: QR Code + Pairing Payload
        var rightPanel = new Panel { Left = 456, Top = 16, Width = 276, Height = 570 };
        rightPanel.Controls.Add(new Label { Text = "Scan QR in Mobile App", Left = 0, Top = 0, AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) });
        _qrBox.Left = 0; _qrBox.Top = 28;
        rightPanel.Controls.Add(_qrBox);

        rightPanel.Controls.Add(new Label { Text = "Pairing JSON Payload:", Left = 0, Top = 280, AutoSize = true });
        _txtPairingJson.Left = 0; _txtPairingJson.Top = 302; _txtPairingJson.Width = 268;
        rightPanel.Controls.Add(_txtPairingJson);

        var btnCopyJson = new Button { Text = "Copy Pairing JSON", Left = 0, Top = 396, Width = 140, Height = 30 };
        btnCopyJson.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_txtPairingJson.Text))
            {
                Clipboard.SetText(_txtPairingJson.Text);
                AppendLog("Pairing JSON copied to clipboard.");
            }
        };
        rightPanel.Controls.Add(btnCopyJson);

        var btnUninstall = new Button { Text = "Uninstall", Left = 152, Top = 396, Width = 116, Height = 30 };
        btnUninstall.Click += (_, _) => UninstallAll();
        rightPanel.Controls.Add(btnUninstall);

        Controls.Add(leftPanel);
        Controls.Add(rightPanel);
    }

    private void LoadSavedConfig()
    {
        try
        {
            var cfg = ConfigStore.Load();
            _txtDomain.Text = string.IsNullOrWhiteSpace(cfg.Domain) ? "." : cfg.Domain;
            if (!string.IsNullOrWhiteSpace(cfg.Username))
            {
                _txtUsername.Text = cfg.Username;
            }
            _numPort.Value = Math.Clamp(cfg.Port, 1024, 65535);
            RefreshDeviceList(cfg);
        }
        catch (Exception ex)
        {
            AppendLog($"Config load error: {ex.Message}");
        }
    }

    private void SaveCredentials()
    {
        if (string.IsNullOrWhiteSpace(_txtUsername.Text) || string.IsNullOrWhiteSpace(_txtPassword.Text))
        {
            MessageBox.Show("Please enter both your Windows username and password.", "FingerUnlock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string domain = string.IsNullOrWhiteSpace(_txtDomain.Text) ? "." : _txtDomain.Text.Trim();
        string user = _txtUsername.Text.Trim();
        string pass = _txtPassword.Text;

        if (!InstallerHelper.VerifyWindowsCredentials(domain, user, pass, out string winErr))
        {
            var choice = MessageBox.Show(
                $"Windows rejected this password check ({winErr}).\n\nNote: Use your actual Windows / Microsoft account password, NOT a 4-digit Windows Hello PIN.\n\nSave anyway?",
                "Credential Verification Warning",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (choice != DialogResult.Yes)
            {
                return;
            }
        }

        try
        {
            var cfg = ConfigStore.Load();
            cfg.Domain = domain;
            cfg.Username = user;
            cfg.Port = (int)_numPort.Value;
            cfg.EncryptedPasswordBase64 = ConfigStore.ProtectString(pass);
            ConfigStore.Save(cfg);
            _txtPassword.Clear();
            AppendLog("Windows credentials verified, encrypted with DPAPI, and saved.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Save Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void InstallProviderAndService()
    {
        try
        {
            string msg = InstallerHelper.InstallAll((int)_numPort.Value);
            AppendLog(msg);
            RefreshStatus();
            MessageBox.Show(msg, "Installation Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Install Error (Run as Administrator)", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void UninstallAll()
    {
        try
        {
            string msg = InstallerHelper.UninstallAll();
            AppendLog(msg);
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Uninstall Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void GenerateNewDeviceQr()
    {
        try
        {
            var cfg = ConfigStore.Load();
            cfg.Port = (int)_numPort.Value;

            string deviceId = "phone-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
            string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            string name = string.IsNullOrWhiteSpace(_txtDeviceName.Text) ? "Mobile Phone" : _txtDeviceName.Text.Trim();

            cfg.Devices.Add(new PairedDevice
            {
                DeviceId = deviceId,
                DeviceName = name,
                EncryptedSecretBase64 = ConfigStore.ProtectString(secret),
                PairedAtUtc = DateTime.UtcNow
            });
            ConfigStore.Save(cfg);
            RefreshDeviceList(cfg);

            string lanIp = GetLocalLanIp();
            var qrPayload = JsonSerializer.Serialize(new
            {
                pcName = Environment.MachineName,
                host = lanIp,
                port = cfg.Port,
                deviceId,
                secret
            });

            _txtPairingJson.Text = qrPayload;
            using var qrGen = new QRCodeGenerator();
            using var qrData = qrGen.CreateQrCode(qrPayload, QRCodeGenerator.ECCLevel.M);
            using var qrCode = new QRCode(qrData);
            _qrBox.Image?.Dispose();
            _qrBox.Image = qrCode.GetGraphic(8);

            AppendLog($"Generated pairing QR for {name} ({deviceId}) at {lanIp}:{cfg.Port}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "QR Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RevokeSelectedDevice()
    {
        if (_lstDevices.SelectedIndex < 0) return;
        var cfg = ConfigStore.Load();
        if (_lstDevices.SelectedIndex < cfg.Devices.Count)
        {
            var removed = cfg.Devices[_lstDevices.SelectedIndex];
            cfg.Devices.RemoveAt(_lstDevices.SelectedIndex);
            ConfigStore.Save(cfg);
            RefreshDeviceList(cfg);
            AppendLog($"Revoked device: {removed.DeviceName} ({removed.DeviceId})");
        }
    }

    private void RefreshDeviceList(AgentConfig cfg)
    {
        _lstDevices.Items.Clear();
        foreach (var d in cfg.Devices)
        {
            _lstDevices.Items.Add($"{d.DeviceName} ({d.DeviceId})");
        }
    }

    private void RefreshStatus()
    {
        string svc = InstallerHelper.GetServiceStatus();
        string admin = InstallerHelper.IsAdministrator() ? "Admin" : "Standard User";
        _lblStatus.Text = $"Service: {svc}  |  LAN IP: {GetLocalLanIp()}  |  Mode: {admin}";
    }

    private void AppendLog(string message)
    {
        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private static string GetLocalLanIp()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var ip in ni.GetIPProperties().UnicastAddresses)
            {
                if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                {
                    return ip.Address.ToString();
                }
            }
        }
        return "127.0.0.1";
    }
}
