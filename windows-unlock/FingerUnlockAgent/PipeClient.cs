using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace FingerUnlockAgent;

public static class PipeClient
{
    private const string PipeName = "FingerUnlockPipe";
    private const uint UnlockMagic = 0x46554C4B; // 'FULK'

    public static async Task<bool> SendUnlockAsync(string domain, string username, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("Windows username is not configured.");
        }

        string safeDomain = string.IsNullOrWhiteSpace(domain) ? "." : domain.Trim();
        string safeUser = username.Trim();

        byte[] domainBytes = Encoding.Unicode.GetBytes(safeDomain);
        byte[] userBytes = Encoding.Unicode.GetBytes(safeUser);
        byte[] passBytes = Encoding.Unicode.GetBytes(password);

        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(3000, ct);

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, Encoding.Unicode, leaveOpen: true))
            {
                bw.Write(UnlockMagic);
                bw.Write((uint)safeDomain.Length);
                bw.Write((uint)safeUser.Length);
                bw.Write((uint)password.Length);
                bw.Write(domainBytes);
                bw.Write(userBytes);
                bw.Write(passBytes);
            }

            byte[] frame = ms.ToArray();
            try
            {
                await pipe.WriteAsync(frame, ct);
                await pipe.FlushAsync(ct);

                byte[] ackBuf = new byte[1];
                int read = await pipe.ReadAsync(ackBuf, ct);
                return read == 1 && ackBuf[0] == 0x01;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(frame);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passBytes);
        }
    }
}
