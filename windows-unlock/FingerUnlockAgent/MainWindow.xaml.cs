using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace FingerUnlockAgent;

public partial class MainWindow : Window
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private static readonly HttpClient LocalProbeClient = new() { Timeout = TimeSpan.FromSeconds(3) };

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public MainWindow()
    {
        InitializeComponent();
        ApplyGeneratedWindowIcon();
        LoadSavedConfig();
        RefreshStatus();
        AppendLog("FingerUnlock Agent initialized.");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions
        }
    }

    private void ApplyGeneratedWindowIcon()
    {
        try
        {
            const int size = 64;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var bgBrush = new SolidColorBrush(Color.FromRgb(13, 148, 136));
                dc.DrawRoundedRectangle(bgBrush, null, new Rect(0, 0, size, size), 14, 14);

                var whitePen = new Pen(Brushes.White, 4.0)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };

                var shield = Geometry.Parse("M 32,8 L 13,16 V 30 C 13,43 21,54 32,58 C 43,54 51,43 51,30 V 16 Z");
                dc.DrawGeometry(null, whitePen, shield);

                var arc = Geometry.Parse("M 23,30 C 23,24.5 27,20.5 32,20.5 C 37,20.5 41,24.5 41,30 C 41,35.5 38,40.5 33.5,43");
                dc.DrawGeometry(null, whitePen, arc);
                dc.DrawLine(whitePen, new Point(32, 28), new Point(32, 37));
            }

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            Icon = rtb;
        }
        catch
        {
            // Safe fallback if icon rendering fails
        }
    }

    private void NavTab_Changed(object sender, RoutedEventArgs e)
    {
        if (PanelSetupGuide == null ||
            PanelDiagnostics == null ||
            PanelAccountService == null ||
            PanelPairMobile == null ||
            PanelActivityLogs == null)
        {
            return;
        }

        PanelSetupGuide.Visibility = NavSetup.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelDiagnostics.Visibility = NavDiagnostics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelAccountService.Visibility = NavAccount.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelPairMobile.Visibility = NavPair.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelActivityLogs.Visibility = NavLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (NavDiagnostics.IsChecked == true)
        {
            RefreshStatus();
        }
    }

    private void BtnGoDiagnostics_Click(object sender, RoutedEventArgs e) => NavDiagnostics.IsChecked = true;
    private void BtnGoAccount_Click(object sender, RoutedEventArgs e) => NavAccount.IsChecked = true;
    private void BtnGoPair_Click(object sender, RoutedEventArgs e) => NavPair.IsChecked = true;
    private void BtnRefreshStatus_Click(object sender, RoutedEventArgs e) => RefreshStatus();

    private async void BtnPingLocal_Click(object sender, RoutedEventArgs e)
    {
        var cfg = ConfigStore.Load();
        string url = $"http://127.0.0.1:{cfg.Port}/ping";
        TxtPingResult.Text = $"Sending GET {url} ...";
        TxtPingResult.Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175));

        var sw = Stopwatch.StartNew();
        try
        {
            string body = await LocalProbeClient.GetStringAsync(url);
            sw.Stop();
            TxtPingResult.Text = $"OK ({sw.ElapsedMilliseconds} ms) → {body}";
            TxtPingResult.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            AppendLog($"Local /ping probe succeeded in {sw.ElapsedMilliseconds} ms.");
        }
        catch (Exception ex)
        {
            sw.Stop();
            TxtPingResult.Text = $"FAILED ({sw.ElapsedMilliseconds} ms): {ex.Message}\nEnsure FingerUnlockService is Running in the Account & Service tab.";
            TxtPingResult.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            AppendLog($"Local /ping probe failed: {ex.Message}");
        }
    }

    private void BtnElevate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            InstallerHelper.RestartAsAdministrator();
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not restart as Administrator: {ex.Message}", "FingerUnlock", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadSavedConfig()
    {
        try
        {
            var cfg = ConfigStore.Load();
            TxtDomain.Text = string.IsNullOrWhiteSpace(cfg.Domain) ? "." : cfg.Domain;
            TxtUsername.Text = string.IsNullOrWhiteSpace(cfg.Username) ? Environment.UserName : cfg.Username;
            TxtPort.Text = Math.Clamp(cfg.Port, 1024, 65535).ToString();
            RefreshDeviceList(cfg);
        }
        catch (Exception ex)
        {
            AppendLog($"Config load error: {ex.Message}");
        }
    }

    private void BtnSaveCreds_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtUsername.Text) || string.IsNullOrWhiteSpace(TxtPassword.Password))
        {
            MessageBox.Show("Please enter both your Windows username and password.", "FingerUnlock", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(TxtPort.Text.Trim(), out int port) || port < 1024 || port > 65535)
        {
            MessageBox.Show("Wi-Fi TCP Port must be between 1024 and 65535.", "Invalid Port", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string domain = string.IsNullOrWhiteSpace(TxtDomain.Text) ? "." : TxtDomain.Text.Trim();
        string user = TxtUsername.Text.Trim();
        string pass = TxtPassword.Password;

        if (!InstallerHelper.VerifyWindowsCredentials(domain, user, pass, out string winErr))
        {
            var choice = MessageBox.Show(
                $"Windows rejected this password check ({winErr}).\n\nNote: Use your actual Windows / Microsoft account password, NOT a 4-digit Windows Hello PIN.\n\nSave anyway?",
                "Credential Verification Warning",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (choice != MessageBoxResult.Yes)
            {
                return;
            }
        }

        try
        {
            var cfg = ConfigStore.Load();
            cfg.Domain = domain;
            cfg.Username = user;
            cfg.Port = port;
            cfg.EncryptedPasswordBase64 = ConfigStore.ProtectString(pass);
            ConfigStore.Save(cfg);
            TxtPassword.Clear();
            TxtCredSaveStatus.Text = "Saved & encrypted via DPAPI.";
            TxtCredSaveStatus.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            AppendLog("Windows credentials verified, encrypted with DPAPI, and saved.");
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Save Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnInstall_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtPort.Text.Trim(), out int port) || port < 1024 || port > 65535)
        {
            port = 59421;
        }

        try
        {
            string msg = InstallerHelper.InstallAll(port);
            AppendLog(msg);
            RefreshStatus();
            MessageBox.Show(msg, "Installation Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Install Error (Run as Administrator)", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnStartService_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            InstallerHelper.StartService();
            AppendLog("FingerUnlockService started.");
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Start Service Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnStopService_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            InstallerHelper.StopService();
            AppendLog("FingerUnlockService stopped.");
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Stop Service Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnUninstall_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string msg = InstallerHelper.UninstallAll();
            AppendLog(msg);
            RefreshStatus();
            MessageBox.Show(msg, "Uninstalled", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Uninstall Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnGenerateQr_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtPort.Text.Trim(), out int port) || port < 1024 || port > 65535)
        {
            port = 59421;
        }

        try
        {
            var cfg = ConfigStore.Load();
            cfg.Port = port;

            string deviceId = "phone-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
            string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            string name = string.IsNullOrWhiteSpace(TxtDeviceName.Text) ? "Mobile Phone" : TxtDeviceName.Text.Trim();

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
            string qrPayload = JsonSerializer.Serialize(new
            {
                pcName = Environment.MachineName,
                host = lanIp,
                port = cfg.Port,
                deviceId,
                secret
            });

            TxtPairingJson.Text = qrPayload;
            RenderQrBitmap(qrPayload);
            RefreshStatus();
            AppendLog($"Generated pairing QR for {name} ({deviceId}) at {lanIp}:{cfg.Port}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "QR Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RenderQrBitmap(string payload)
    {
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(qrData);
        byte[] pngBytes = pngQr.GetGraphic(10);

        using var ms = new MemoryStream(pngBytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();

        QrImage.Source = bmp;
        TxtQrPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void BtnRevokeDevice_Click(object sender, RoutedEventArgs e)
    {
        if (LstDevices.SelectedIndex < 0) return;
        var cfg = ConfigStore.Load();
        if (LstDevices.SelectedIndex < cfg.Devices.Count)
        {
            var removed = cfg.Devices[LstDevices.SelectedIndex];
            cfg.Devices.RemoveAt(LstDevices.SelectedIndex);
            ConfigStore.Save(cfg);
            RefreshDeviceList(cfg);
            RefreshStatus();
            AppendLog($"Revoked device: {removed.DeviceName} ({removed.DeviceId})");
        }
    }

    private void BtnCopyJson_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(TxtPairingJson.Text))
        {
            Clipboard.SetText(TxtPairingJson.Text);
            AppendLog("Pairing JSON copied to clipboard.");
        }
    }

    private void BtnClearLogs_Click(object sender, RoutedEventArgs e)
    {
        TxtLogs.Clear();
    }

    private void RefreshDeviceList(AgentConfig cfg)
    {
        LstDevices.Items.Clear();
        foreach (var d in cfg.Devices)
        {
            LstDevices.Items.Add($"{d.DeviceName}  ({d.DeviceId})");
        }
    }

    private void RefreshStatus()
    {
        bool isAdmin = InstallerHelper.IsAdministrator();
        bool dllInSys32 = InstallerHelper.IsProviderDllInSystem32();
        bool regReady = InstallerHelper.IsProviderRegisteredInRegistry();
        string svcStatus = InstallerHelper.GetServiceStatus();
        bool fwReady = InstallerHelper.IsFirewallRulePresent();
        string lanIp = GetLocalLanIp();

        AgentConfig cfg;
        try { cfg = ConfigStore.Load(); }
        catch { cfg = new AgentConfig(); }

        bool portListening = InstallerHelper.IsPortListening(cfg.Port);
        bool credsSaved = !string.IsNullOrWhiteSpace(cfg.Username) && !string.IsNullOrWhiteSpace(cfg.EncryptedPasswordBase64);

        var green = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        var amber = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        var crimson = new SolidColorBrush(Color.FromRgb(239, 68, 68));

        TxtSidebarIp.Text = $"LAN IP: {lanIp}:{cfg.Port}";
        TxtSidebarService.Text = $"Service: {svcStatus}";
        TxtSidebarService.Foreground = svcStatus == "Running" ? green : amber;

        TxtSidebarAdmin.Text = isAdmin ? "Role: Administrator" : "Role: Standard User";
        TxtSidebarAdmin.Foreground = isAdmin ? green : amber;
        BtnElevateSidebar.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        // Live Diagnostics Tab Badges
        DiagAdminBadge.Text = isAdmin ? "Elevated (Admin)" : "Standard User";
        DiagAdminBadge.Foreground = isAdmin ? green : amber;

        DiagDllBadge.Text = dllInSys32 ? "Present" : "Missing";
        DiagDllBadge.Foreground = dllInSys32 ? green : crimson;

        DiagRegBadge.Text = regReady ? "Registered" : "Not Registered";
        DiagRegBadge.Foreground = regReady ? green : crimson;

        DiagSvcBadge.Text = svcStatus;
        DiagSvcBadge.Foreground = svcStatus == "Running" ? green : (svcStatus == "Stopped" ? amber : crimson);

        DiagFwBadge.Text = fwReady ? "Allowed (Private)" : "Rule Missing";
        DiagFwBadge.Foreground = fwReady ? green : amber;

        DiagPortBadge.Text = portListening ? $"Listening :{cfg.Port}" : "Not Listening";
        DiagPortBadge.Foreground = portListening ? green : amber;
        DiagPortSub.Text = $"TCP port {cfg.Port} on local LAN interfaces";

        DiagCredsBadge.Text = credsSaved ? "Saved (DPAPI)" : "Not Configured";
        DiagCredsBadge.Foreground = credsSaved ? green : amber;

        DiagDevicesBadge.Text = $"{cfg.Devices.Count} Paired";
        DiagDevicesBadge.Foreground = cfg.Devices.Count > 0 ? green : amber;
    }

    private void AppendLog(string message)
    {
        TxtLogs.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        TxtLogs.ScrollToEnd();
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
