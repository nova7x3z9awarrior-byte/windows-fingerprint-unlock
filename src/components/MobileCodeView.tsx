import { useMemo, useState } from 'react';
import { Check, Copy } from 'lucide-react';
import type { PairingProfile } from './PairingSimulator';

type MobilePlatform = 'android' | 'react-native' | 'flutter';

interface MobileCodeViewProps {
  profile: PairingProfile;
}

export function MobileCodeView({ profile }: MobileCodeViewProps) {
  const [platform, setPlatform] = useState<MobilePlatform>('android');
  const [copied, setCopied] = useState(false);

  const code = useMemo(() => {
    const host = profile.host.trim() || '192.168.1.45';
    const port = profile.port || 59421;

    if (platform === 'android') {
      return `// Android Kotlin (BiometricPrompt + OkHttp + HMAC-SHA256)
// Dependencies: androidx.biometric:biometric:1.1.0, com.squareup.okhttp3:okhttp:4.12.0

import android.os.Bundle
import androidx.biometric.BiometricPrompt
import androidx.core.content.ContextCompat
import androidx.fragment.app.FragmentActivity
import okhttp3.*
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec
import kotlin.concurrent.thread

class UnlockHelper(private val activity: FragmentActivity) {
    private val host = "${host}"
    private val port = ${port}
    private val deviceId = "${profile.deviceId}"
    private val secret = "${profile.secret}"
    private val client = OkHttpClient()

    fun unlockWithFingerprint(onResult: (Boolean, String) -> Unit) {
        val executor = ContextCompat.getMainExecutor(activity)
        val prompt = BiometricPrompt(activity, executor,
            object : BiometricPrompt.AuthenticationCallback() {
                override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) {
                    sendSignedUnlock(onResult)
                }
                override fun onAuthenticationError(code: Int, errString: CharSequence) {
                    onResult(false, errString.toString())
                }
            })

        val info = BiometricPrompt.PromptInfo.Builder()
            .setTitle("Unlock ${profile.pcName}")
            .setSubtitle("Verify fingerprint to unlock your Windows PC")
            .setNegativeButtonText("Cancel")
            .build()
        prompt.authenticate(info)
    }

    private fun sendSignedUnlock(onResult: (Boolean, String) -> Unit) {
        thread {
            try {
                val baseUrl = "http://$host:$port"
                val challengeReq = Request.Builder()
                    .url("$baseUrl/challenge")
                    .post("{}".toRequestBody("application/json".toMediaType()))
                    .build()

                val nonce = client.newCall(challengeReq).execute().use { resp ->
                    JSONObject(resp.body!!.string()).getString("nonce")
                }

                val timestamp = System.currentTimeMillis() / 1000L
                val signature = hmacSha256Hex(secret, "$deviceId:$nonce:$timestamp")

                val payload = JSONObject().apply {
                    put("deviceId", deviceId)
                    put("nonce", nonce)
                    put("timestamp", timestamp)
                    put("signature", signature)
                }

                val unlockReq = Request.Builder()
                    .url("$baseUrl/unlock")
                    .post(payload.toString().toRequestBody("application/json".toMediaType()))
                    .build()

                client.newCall(unlockReq).execute().use { resp ->
                    onResult(resp.isSuccessful, resp.body?.string() ?: "")
                }
            } catch (e: Exception) {
                onResult(false, e.message ?: "Network error")
            }
        }
    }

    private fun hmacSha256Hex(key: String, msg: String): String {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key.toByteArray(Charsets.UTF_8), "HmacSHA256"))
        return mac.doFinal(msg.toByteArray(Charsets.UTF_8)).joinToString("") { "%02x".format(it) }
    }
}`;
    }

    if (platform === 'react-native') {
      return `// React Native / Expo (expo-local-authentication + crypto-js)
import * as LocalAuthentication from 'expo-local-authentication';
import CryptoJS from 'crypto-js';

export async function unlockWindowsPc(pairing = {
  host: '${host}',
  port: ${port},
  deviceId: '${profile.deviceId}',
  secret: '${profile.secret}',
}) {
  const auth = await LocalAuthentication.authenticateAsync({
    promptMessage: 'Scan fingerprint to unlock ${profile.pcName}',
  });
  if (!auth.success) {
    throw new Error('Fingerprint verification cancelled');
  }

  const baseUrl = \`http://\${pairing.host}:\${pairing.port}\`;
  const challengeRes = await fetch(\`\${baseUrl}/challenge\`, { method: 'POST' });
  const { nonce } = await challengeRes.json();

  const timestamp = Math.floor(Date.now() / 1000);
  const message = \`\${pairing.deviceId}:\${nonce}:\${timestamp}\`;
  const signature = CryptoJS.HmacSHA256(message, pairing.secret).toString(CryptoJS.enc.Hex);

  const unlockRes = await fetch(\`\${baseUrl}/unlock\`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      deviceId: pairing.deviceId,
      nonce,
      timestamp,
      signature,
    }),
  });

  return unlockRes.json();
}`;
    }

    return `// Flutter (local_auth + http + crypto packages)
import 'dart:convert';
import 'package:crypto/crypto.dart';
import 'package:http/http.dart' as http;
import 'package:local_auth/local_auth.dart';

Future<bool> unlockWindowsPc() async {
  const host = '${host}';
  const port = ${port};
  const deviceId = '${profile.deviceId}';
  const secret = '${profile.secret}';

  final auth = LocalAuthentication();
  final didAuthenticate = await auth.authenticate(
    localizedReason: 'Scan fingerprint to unlock ${profile.pcName}',
    options: const AuthenticationOptions(biometricOnly: true),
  );
  if (!didAuthenticate) return false;

  final challengeUri = Uri.parse('http://$host:$port/challenge');
  final challengeRes = await http.post(challengeUri);
  final nonce = jsonDecode(challengeRes.body)['nonce'] as String;

  final timestamp = DateTime.now().millisecondsSinceEpoch ~/ 1000;
  final message = '$deviceId:$nonce:$timestamp';
  final hmac = Hmac(sha256, utf8.encode(secret));
  final signature = hmac.convert(utf8.encode(message)).toString();

  final unlockRes = await http.post(
    Uri.parse('http://$host:$port/unlock'),
    headers: {'Content-Type': 'application/json'},
    body: jsonEncode({
      'deviceId': deviceId,
      'nonce': nonce,
      'timestamp': timestamp,
      'signature': signature,
    }),
  );

  return unlockRes.statusCode == 200;
}`;
  }, [platform, profile]);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      setTimeout(() => setCopied(false), 1800);
    } catch {
      // Ignore clipboard failures
    }
  };

  return (
    <section className="bg-white border border-slate-200 rounded-xl p-6">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-5 border-b border-slate-100">
        <div>
          <h2 className="text-lg font-semibold text-slate-900">Mobile App Integration Code</h2>
          <p className="text-sm text-slate-600 mt-1">
            Drop this snippet into your mobile app. It verifies the phone fingerprint first, requests a single-use nonce, and sends the signed unlock packet.
          </p>
        </div>

        <div className="flex items-center gap-3 shrink-0">
          <div className="flex items-center gap-1 p-1 bg-slate-100 rounded-lg">
            <button
              type="button"
              onClick={() => setPlatform('android')}
              className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors whitespace-nowrap shrink-0 ${
                platform === 'android'
                  ? 'bg-white text-slate-900 shadow-sm'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Android Kotlin
            </button>
            <button
              type="button"
              onClick={() => setPlatform('react-native')}
              className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors whitespace-nowrap shrink-0 ${
                platform === 'react-native'
                  ? 'bg-white text-slate-900 shadow-sm'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              React Native
            </button>
            <button
              type="button"
              onClick={() => setPlatform('flutter')}
              className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors whitespace-nowrap shrink-0 ${
                platform === 'flutter'
                  ? 'bg-white text-slate-900 shadow-sm'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Flutter
            </button>
          </div>

          <button
            type="button"
            onClick={handleCopy}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 text-xs font-medium text-white bg-slate-900 rounded-lg hover:bg-slate-800 transition-colors whitespace-nowrap shrink-0"
          >
            {copied ? <Check className="w-3.5 h-3.5" /> : <Copy className="w-3.5 h-3.5" />}
            {copied ? 'Copied' : 'Copy Code'}
          </button>
        </div>
      </div>

      <pre className="mt-5 p-4 text-xs font-mono bg-slate-950 text-slate-100 rounded-lg overflow-x-auto leading-relaxed max-h-[520px]">
        {code}
      </pre>

      <div className="mt-5 pt-4 border-t border-slate-100 grid grid-cols-1 md:grid-cols-3 gap-4 text-xs text-slate-600">
        <div>
          <div className="font-semibold text-slate-900">1. Permissions Required</div>
          <p className="mt-1 leading-relaxed">
            Request <span className="font-mono text-slate-800">USE_BIOMETRIC</span>, <span className="font-mono text-slate-800">INTERNET</span>, and <span className="font-mono text-slate-800">CAMERA</span> (for QR pairing).
          </p>
        </div>
        <div>
          <div className="font-semibold text-slate-900">2. Allow Local LAN HTTP</div>
          <p className="mt-1 leading-relaxed">
            On Android 9+, set <span className="font-mono text-slate-800">android:usesCleartextTraffic="true"</span> or whitelist local <span className="font-mono text-slate-800">192.168.x.x</span> in Network Security Config.
          </p>
        </div>
        <div>
          <div className="font-semibold text-slate-900">3. Save Scanned QR Fields</div>
          <p className="mt-1 leading-relaxed">
            Store <span className="font-mono text-slate-800">host</span>, <span className="font-mono text-slate-800">port</span>, <span className="font-mono text-slate-800">deviceId</span>, and <span className="font-mono text-slate-800">secret</span> in EncryptedSharedPreferences / Keychain.
          </p>
        </div>
      </div>
    </section>
  );
}
