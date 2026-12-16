export interface RepoFileSpec {
  path: string;
  role: string;
  language: string;
  summary: string;
  snippet: string;
}

export const WINDOWS_REPO_FILES: RepoFileSpec[] = [
  {
    path: '.github/workflows/build-windows.yml',
    role: 'GitHub Actions Pipeline',
    language: 'yaml',
    summary: 'Compiles C++ Credential Provider DLL (x64) and publishes self-contained FingerUnlockAgent.exe on windows-latest.',
    snippet: `name: Build Windows EXE & Credential Provider
on:
  push:
    branches: [ main, master ]
  workflow_dispatch:

jobs:
  build-windows:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: "8.0.x"
      - name: Build C++ Credential Provider (x64)
        shell: pwsh
        run: |
          cmake -S windows-unlock/CredentialProvider -B build-cp -A x64
          cmake --build build-cp --config Release
      - name: Publish FingerUnlockAgent.exe
        shell: pwsh
        run: |
          dotnet publish windows-unlock/FingerUnlockAgent/FingerUnlockAgent.csproj \`
            -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish-agent
      - uses: actions/upload-artifact@v4
        with:
          name: FingerUnlock-Windows-x64
          path: FingerUnlock-Windows-x64.zip`,
  },
  {
    path: 'windows-unlock/CredentialProvider/CUnlockProvider.cpp',
    role: 'Windows Lock Screen DLL',
    language: 'cpp',
    summary: 'Implements ICredentialProvider and listens on privileged Named Pipe \\\\.\\pipe\\FingerUnlockPipe (LocalSystem & Admins only).',
    snippet: `// Restrict Named Pipe access strictly to LocalSystem (SY) and Administrators (BA)
ConvertStringSecurityDescriptorToSecurityDescriptorW(
    L"D:(A;;GA;;;SY)(A;;GA;;;BA)",
    SDDL_REVISION_1,
    &pSD,
    nullptr);

// On valid payload from FingerUnlockAgent service:
EnterCriticalSection(&_cs);
_pendingDomain = std::move(domain);
_pendingUser = std::move(user);
_pendingPass = std::move(pass);
_hasPendingUnlock = true;
LeaveCriticalSection(&_cs);

if (_pCredProviderEvents) {
    _pCredProviderEvents->CredentialsChanged(_upAdviseContext);
}`,
  },
  {
    path: 'windows-unlock/CredentialProvider/CUnlockCredential.cpp',
    role: 'Credential Serialization',
    language: 'cpp',
    summary: 'Enables auto-logon in SetSelected when pending credentials exist and serializes KERB_INTERACTIVE_UNLOCK_LOGON for Windows LogonUI.',
    snippet: `IFACEMETHODIMP CUnlockCredential::SetSelected(BOOL* pbAutoLogon) {
    if (pbAutoLogon) {
        *pbAutoLogon = (_pProvider && _pProvider->HasPendingCredentials()) ? TRUE : FALSE;
    }
    return S_OK;
}

std::wstring domain, username, password;
if (!_pProvider->ConsumePendingCredentials(domain, username, password)) {
    return S_OK;
}
ULONG ulAuthPackage = 0;
HRESULT hr = RetrieveNegotiateAuthPackage(&ulAuthPackage);
if (SUCCEEDED(hr)) {
    hr = KerbInteractiveUnlockLogonPack(
        _cpus, domain.c_str(), username.c_str(), password.c_str(),
        &pcpcs->rgbSerialization, &pcpcs->cbSerialization);
    if (SUCCEEDED(hr)) {
        pcpcs->ulAuthenticationPackage = ulAuthPackage;
        pcpcs->clsidCredentialProvider = CLSID_FingerUnlockProvider;
        *pcpgsr = CPGSR_RETURN_CREDENTIAL_FINISHED;
    }
}
SecureZeroMemory(&password[0], password.size() * sizeof(wchar_t));`,
  },
  {
    path: 'windows-unlock/FingerUnlockAgent/UnlockHttpServer.cs',
    role: 'Hardened HTTP API',
    language: 'csharp',
    summary: 'Handles /ping, /challenge (15s nonce), and /unlock with HMAC-SHA256 verification, 30s skew check, and 5-attempt/60s IP rate lockout.',
    snippet: `if (IsIpLockedOut(remoteIp)) {
    await WriteJsonAsync(stream, 429, new { ok = false, error = "Locked out for 60s." }, ct);
    return;
}
string message = $"{payload.DeviceId}:{payload.Nonce}:{payload.Timestamp}";
using var hmac = new HMACSHA256(secretBytes);
byte[] expectedBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(message));
if (!CryptographicOperations.FixedTimeEquals(providedBytes, expectedUtf8)) {
    RecordFailure(remoteIp);
    await WriteJsonAsync(stream, 401, new { ok = false, error = "Invalid signature" }, ct);
    return;
}
bool pipeOk = await PipeClient.SendUnlockAsync(cfg.Domain, cfg.Username, password, ct);`,
  },
  {
    path: 'windows-unlock/FingerUnlockAgent/ConfigStore.cs',
    role: 'DPAPI Encrypted Vault',
    language: 'csharp',
    summary: 'Protects Windows password and phone pairing secrets with Windows DPAPI (LocalMachine) under C:\\ProgramData\\FingerUnlock.',
    snippet: `public static string ProtectString(string plainText) {
    byte[] raw = Encoding.UTF8.GetBytes(plainText);
    try {
        byte[] encrypted = ProtectedData.Protect(raw, Entropy, DataProtectionScope.LocalMachine);
        return Convert.ToBase64String(encrypted);
    } finally {
        CryptographicOperations.ZeroMemory(raw);
    }
}`,
  },
  {
    path: 'windows-unlock/install.bat',
    role: 'One-Click Elevated Installer',
    language: 'bat',
    summary: 'Copies FingerUnlockAgent.exe and FingerUnlockProvider.dll to C:\\Program Files\\FingerUnlock and registers service + firewall.',
    snippet: `set TARGET_DIR=C:\\Program Files\\FingerUnlock
mkdir "%TARGET_DIR%" 2>nul
copy /Y "%~dp0FingerUnlockAgent.exe" "%TARGET_DIR%\\FingerUnlockAgent.exe"
copy /Y "%~dp0FingerUnlockProvider.dll" "%TARGET_DIR%\\FingerUnlockProvider.dll"

"%TARGET_DIR%\\FingerUnlockAgent.exe" --install
start "" "%TARGET_DIR%\\FingerUnlockAgent.exe"`,
  },
];
