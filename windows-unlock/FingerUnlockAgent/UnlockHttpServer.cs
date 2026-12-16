using System.IO;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FingerUnlockAgent;

public sealed class UnlockHttpServer : IDisposable
{
    private readonly int _port;
    private readonly Action<string> _log;
    private readonly ConcurrentDictionary<string, DateTime> _nonces = new();
    private readonly ConcurrentDictionary<string, FailureTracker> _rateLimits = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    private sealed class FailureTracker
    {
        public int Count;
        public DateTime WindowStartUtc;
        public DateTime LockedUntilUtc;
    }

    public UnlockHttpServer(int port, Action<string> log)
    {
        _port = port;
        _log = log;
    }

    public void Start()
    {
        if (_listener != null) return;
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, _port);
        _listener.Start();
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
        _log($"Listening on TCP port {_port} for mobile unlock requests.");
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Stop();
        }
        catch
        {
            // Ignore shutdown errors
        }
        finally
        {
            _listener = null;
        }
    }

    public void Dispose() => Stop();

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _log($"Accept error: {ex.Message}");
                await Task.Delay(250, ct);
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken outerCt)
    {
        using var clientCts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
        clientCts.CancelAfter(TimeSpan.FromSeconds(5));
        CancellationToken ct = clientCts.Token;

        string remoteIp = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "unknown";

        using (client)
        {
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 5000;
            using var stream = client.GetStream();

            ParsedHttpRequest? request;
            try
            {
                request = await ReadHttpRequestAsync(stream, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                return;
            }

            if (request == null)
            {
                await WriteJsonAsync(stream, 400, new { ok = false, error = "Malformed HTTP request" }, ct);
                return;
            }

            if (request.Method == "OPTIONS")
            {
                await WriteJsonAsync(stream, 200, new { ok = true }, ct);
                return;
            }

            if (request.Method == "GET" && request.Path == "/ping")
            {
                var cfg = ConfigStore.Load();
                await WriteJsonAsync(stream, 200, new
                {
                    ok = true,
                    pcName = Environment.MachineName,
                    port = cfg.Port,
                    pairedDevices = cfg.Devices.Count
                }, ct);
                return;
            }

            if (request.Method == "POST" && request.Path == "/challenge")
            {
                if (IsIpLockedOut(remoteIp))
                {
                    await WriteJsonAsync(stream, 429, new { ok = false, error = "Too many failed unlock attempts. Try again in 60 seconds." }, ct);
                    return;
                }

                CleanupExpiredNonces();
                if (_nonces.Count >= 20)
                {
                    await WriteJsonAsync(stream, 429, new { ok = false, error = "Too many pending challenges" }, ct);
                    return;
                }

                string nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
                _nonces[nonce] = DateTime.UtcNow.AddSeconds(15);
                await WriteJsonAsync(stream, 200, new { ok = true, nonce, expiresInSec = 15 }, ct);
                return;
            }

            if (request.Method == "POST" && request.Path == "/unlock")
            {
                await HandleUnlockAsync(stream, request.Body, remoteIp, ct);
                return;
            }

            await WriteJsonAsync(stream, 404, new { ok = false, error = "Not found" }, ct);
        }
    }

    private async Task HandleUnlockAsync(NetworkStream stream, string body, string remoteIp, CancellationToken ct)
    {
        if (IsIpLockedOut(remoteIp))
        {
            _log($"Blocked unlock from {remoteIp}: rate limit active.");
            await WriteJsonAsync(stream, 429, new { ok = false, error = "Too many failed attempts. Locked out for 60s." }, ct);
            return;
        }

        UnlockRequest? payload;
        try
        {
            payload = JsonSerializer.Deserialize<UnlockRequest>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch
        {
            await WriteJsonAsync(stream, 400, new { ok = false, error = "Invalid JSON payload" }, ct);
            return;
        }

        if (payload == null ||
            string.IsNullOrWhiteSpace(payload.DeviceId) ||
            string.IsNullOrWhiteSpace(payload.Nonce) ||
            payload.Nonce.Length != 48 ||
            string.IsNullOrWhiteSpace(payload.Signature))
        {
            RecordFailure(remoteIp);
            await WriteJsonAsync(stream, 400, new { ok = false, error = "Missing or malformed fields" }, ct);
            return;
        }

        // Single-use nonce check (15s TTL)
        if (!_nonces.TryRemove(payload.Nonce, out DateTime expiresAt) || DateTime.UtcNow > expiresAt)
        {
            RecordFailure(remoteIp);
            _log($"Rejected unlock from {payload.DeviceId} ({remoteIp}): invalid or expired nonce.");
            await WriteJsonAsync(stream, 401, new { ok = false, error = "Invalid or expired nonce" }, ct);
            return;
        }

        // Timestamp window check (+/- 30 seconds)
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(nowUnix - payload.Timestamp) > 30)
        {
            RecordFailure(remoteIp);
            _log($"Rejected unlock from {payload.DeviceId} ({remoteIp}): clock drift exceeded 30s.");
            await WriteJsonAsync(stream, 401, new { ok = false, error = "Timestamp expired" }, ct);
            return;
        }

        var cfg = ConfigStore.Load();
        var device = cfg.Devices.FirstOrDefault(d =>
            string.Equals(d.DeviceId, payload.DeviceId, StringComparison.OrdinalIgnoreCase));

        if (device == null)
        {
            RecordFailure(remoteIp);
            _log($"Rejected unlock from {remoteIp}: unknown deviceId {payload.DeviceId}.");
            await WriteJsonAsync(stream, 401, new { ok = false, error = "Unknown device" }, ct);
            return;
        }

        byte[] secretBytes = Encoding.UTF8.GetBytes(ConfigStore.UnprotectString(device.EncryptedSecretBase64));
        try
        {
            string message = $"{payload.DeviceId}:{payload.Nonce}:{payload.Timestamp}";
            using var hmac = new HMACSHA256(secretBytes);
            byte[] expectedBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(message));
            string expectedHex = Convert.ToHexString(expectedBytes).ToLowerInvariant();
            byte[] providedBytes = Encoding.UTF8.GetBytes(payload.Signature.Trim().ToLowerInvariant());
            byte[] expectedUtf8 = Encoding.UTF8.GetBytes(expectedHex);

            if (providedBytes.Length != expectedUtf8.Length ||
                !CryptographicOperations.FixedTimeEquals(providedBytes, expectedUtf8))
            {
                RecordFailure(remoteIp);
                _log($"Rejected unlock from {device.DeviceName} ({remoteIp}): HMAC mismatch.");
                await WriteJsonAsync(stream, 401, new { ok = false, error = "Invalid signature" }, ct);
                return;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }

        _rateLimits.TryRemove(remoteIp, out _);

        if (string.IsNullOrWhiteSpace(cfg.Username) || string.IsNullOrWhiteSpace(cfg.EncryptedPasswordBase64))
        {
            await WriteJsonAsync(stream, 500, new { ok = false, error = "Windows credentials not configured on PC" }, ct);
            return;
        }

        string password = ConfigStore.UnprotectString(cfg.EncryptedPasswordBase64);
        try
        {
            bool pipeOk = await PipeClient.SendUnlockAsync(cfg.Domain, cfg.Username, password, ct);
            if (!pipeOk)
            {
                _log("Credential Provider pipe did not acknowledge unlock (is the PC currently locked?).");
                await WriteJsonAsync(stream, 409, new { ok = false, error = "Credential Provider rejected or PC is not on lock screen" }, ct);
                return;
            }

            _log($"Unlock signal accepted for {device.DeviceName} ({device.DeviceId}) from {remoteIp}.");
            await WriteJsonAsync(stream, 200, new { ok = true, unlocked = true }, ct);
        }
        catch (TimeoutException)
        {
            _log("Pipe timeout: lock screen Credential Provider is not active (lock PC with Win+L first).");
            await WriteJsonAsync(stream, 503, new { ok = false, error = "Lock screen listener unavailable. Lock PC with Win+L and retry." }, ct);
        }
        catch (Exception ex)
        {
            _log($"Pipe error: {ex.Message}");
            await WriteJsonAsync(stream, 500, new { ok = false, error = ex.Message }, ct);
        }
        finally
        {
            password = string.Empty;
        }
    }

    private bool IsIpLockedOut(string ip)
    {
        if (!_rateLimits.TryGetValue(ip, out var tracker)) return false;
        lock (tracker)
        {
            if (tracker.LockedUntilUtc > DateTime.UtcNow) return true;
            if ((DateTime.UtcNow - tracker.WindowStartUtc).TotalSeconds > 60)
            {
                _rateLimits.TryRemove(ip, out _);
            }
            return false;
        }
    }

    private void RecordFailure(string ip)
    {
        var tracker = _rateLimits.GetOrAdd(ip, _ => new FailureTracker { WindowStartUtc = DateTime.UtcNow });
        lock (tracker)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - tracker.WindowStartUtc).TotalSeconds > 60)
            {
                tracker.WindowStartUtc = now;
                tracker.Count = 1;
                tracker.LockedUntilUtc = DateTime.MinValue;
            }
            else
            {
                tracker.Count++;
                if (tracker.Count >= 5)
                {
                    tracker.LockedUntilUtc = now.AddSeconds(60);
                    _log($"SECURITY: Rate-limited IP {ip} for 60s after 5 failed unlock attempts.");
                }
            }
        }
    }

    private void CleanupExpiredNonces()
    {
        DateTime now = DateTime.UtcNow;
        foreach (var kv in _nonces)
        {
            if (kv.Value < now)
            {
                _nonces.TryRemove(kv.Key, out _);
            }
        }
    }

    private static async Task<ParsedHttpRequest?> ReadHttpRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var headerBuf = new List<byte>(1024);
        var single = new byte[1];
        int matched = 0;

        while (headerBuf.Count < 8192)
        {
            int n = await stream.ReadAsync(single, ct);
            if (n == 0) return null;
            byte b = single[0];
            headerBuf.Add(b);

            if ((matched == 0 || matched == 2) && b == '\r') matched++;
            else if ((matched == 1 || matched == 3) && b == '\n') matched++;
            else matched = (b == '\r') ? 1 : 0;

            if (matched == 4) break;
        }

        if (matched != 4) return null;

        string headerText = Encoding.ASCII.GetString(headerBuf.ToArray());
        string[] lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;

        string[] requestLine = lines[0].Split(' ');
        if (requestLine.Length < 2) return null;

        string method = requestLine[0].ToUpperInvariant();
        string path = requestLine[1].Split('?')[0];
        int contentLength = 0;

        foreach (string line in lines.Skip(1))
        {
            int idx = line.IndexOf(':');
            if (idx > 0)
            {
                string key = line[..idx].Trim();
                string val = line[(idx + 1)..].Trim();
                if (key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(val, out int len) && len >= 0 && len <= 16384)
                {
                    contentLength = len;
                }
            }
        }

        string body = string.Empty;
        if (contentLength > 0)
        {
            byte[] bodyBytes = new byte[contentLength];
            int totalRead = 0;
            while (totalRead < contentLength)
            {
                int r = await stream.ReadAsync(bodyBytes.AsMemory(totalRead, contentLength - totalRead), ct);
                if (r == 0) return null;
                totalRead += r;
            }
            body = Encoding.UTF8.GetString(bodyBytes);
        }

        return new ParsedHttpRequest(method, path, body);
    }

    private static async Task WriteJsonAsync(NetworkStream stream, int statusCode, object data, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(data);
        byte[] bodyBytes = Encoding.UTF8.GetBytes(json);
        string statusText = statusCode switch
        {
            200 => "OK",
            400 => "Bad Request",
            401 => "Unauthorized",
            404 => "Not Found",
            409 => "Conflict",
            429 => "Too Many Requests",
            503 => "Service Unavailable",
            _ => "Internal Server Error"
        };

        string headers =
            $"HTTP/1.1 {statusCode} {statusText}\r\n" +
            "Content-Type: application/json; charset=utf-8\r\n" +
            "Access-Control-Allow-Origin: *\r\n" +
            "Access-Control-Allow-Headers: Content-Type\r\n" +
            "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Connection: close\r\n\r\n";

        byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
        await stream.WriteAsync(headerBytes, ct);
        await stream.WriteAsync(bodyBytes, ct);
        await stream.FlushAsync(ct);
    }

    private sealed record ParsedHttpRequest(string Method, string Path, string Body);
    private sealed record UnlockRequest(string DeviceId, string Nonce, long Timestamp, string Signature);
}
