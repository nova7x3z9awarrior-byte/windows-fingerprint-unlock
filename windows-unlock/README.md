# FingerUnlock for Windows (Mobile Fingerprint PC Unlock)

This folder contains the complete Windows-side implementation for unlocking your Windows 10/11 Lock Screen (`Win + L`) from a paired mobile app using fingerprint authentication over Wi-Fi.

## Components

1. **`CredentialProvider/` (`FingerUnlockProvider.dll`)**
   - Native C++ Windows COM Credential Provider registered with `LogonUI`.
   - Listens on a privileged Named Pipe (`\\.\pipe\FingerUnlockPipe`) restricted to `LocalSystem` and `Administrators`.
   - Packs `KERB_INTERACTIVE_UNLOCK_LOGON` and triggers instant auto-unlock when signaled.

2. **`FingerUnlockAgent/` (`FingerUnlockAgent.exe`)**
   - Single-file .NET 8 Windows GUI + Windows Service (`--service`).
   - Encrypts your Windows account password and paired device secrets using Windows DPAPI (`DataProtectionScope.LocalMachine`).
   - Generates a Pairing QR Code for your mobile app.
   - Runs a local HTTP/1.1 Challenge-Response (`HMAC-SHA256`) server on TCP port `59421`.

## How to Get the Compiled `.exe` from GitHub

1. Push this repository to GitHub (using the GitHub button in AI Studio).
2. Open your repository on GitHub and click the **Actions** tab.
3. Open the latest **Build Windows EXE & Credential Provider** workflow run.
4. Download the **`FingerUnlock-Windows-x64`** artifact (contains `FingerUnlockAgent.exe`, `FingerUnlockProvider.dll`, `install.bat`, and `uninstall.bat`).

## How to Install on Your Windows PC

1. Extract `FingerUnlock-Windows-x64.zip` to a folder on your Windows 10/11 PC.
2. Right-click **`install.bat`** and select **Run as administrator**.
3. In the **FingerUnlock Agent** window that opens:
   - Enter your Windows username and password and click **Save Credentials Securely**.
   - Enter a name for your phone and click **Generate QR**.
   - Scan the QR code with your mobile app.
4. Press `Win + L` to lock your PC, scan your fingerprint in your mobile app, and your PC unlocks automatically!

## Mobile App Unlock Protocol

1. `POST http://<pc-ip>:59421/challenge` -> returns `{ "ok": true, "nonce": "...", "expiresInSec": 20 }`
2. After `BiometricPrompt` succeeds on the phone:
   - `timestamp = Math.floor(Date.now() / 1000)`
   - `signature = HMAC_SHA256_HEX(secret, `${deviceId}:${nonce}:${timestamp}`)`
   - `POST http://<pc-ip>:59421/unlock` with JSON `{ "deviceId", "nonce", "timestamp", "signature" }`
