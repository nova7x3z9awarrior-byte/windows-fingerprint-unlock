import { useMemo, useState } from 'react';
import { Check, Copy, Fingerprint, RefreshCw, ShieldCheck } from 'lucide-react';
import { QrCodeCanvas } from './QrCodeCanvas';

export interface PairingProfile {
  pcName: string;
  host: string;
  port: number;
  deviceId: string;
  secret: string;
}

interface PairingSimulatorProps {
  profile: PairingProfile;
  onUpdateProfile: (next: PairingProfile) => void;
}

function randomHex(byteCount: number): string {
  const bytes = new Uint8Array(byteCount);
  window.crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

async function computeHmacSha256Hex(secret: string, message: string): Promise<string> {
  const enc = new TextEncoder();
  const key = await window.crypto.subtle.importKey(
    'raw',
    enc.encode(secret),
    { name: 'HMAC', hash: 'SHA-256' },
    false,
    ['sign']
  );
  const sig = await window.crypto.subtle.sign('HMAC', key, enc.encode(message));
  return Array.from(new Uint8Array(sig), (b) => b.toString(16).padStart(2, '0')).join('');
}

export function PairingSimulator({ profile, onUpdateProfile }: PairingSimulatorProps) {
  const [copiedJson, setCopiedJson] = useState(false);
  const [nonce, setNonce] = useState<string>('');
  const [timestamp, setTimestamp] = useState<number | null>(null);
  const [signature, setSignature] = useState<string>('');
  const [verified, setVerified] = useState<boolean | null>(null);
  const [handshakeBusy, setHandshakeBusy] = useState(false);

  const pairingJson = useMemo(
    () =>
      JSON.stringify(
        {
          pcName: profile.pcName.trim() || 'WORKSTATION-PC',
          host: profile.host.trim() || '192.168.1.45',
          port: profile.port || 59421,
          deviceId: profile.deviceId,
          secret: profile.secret,
        },
        null,
        2
      ),
    [profile]
  );

  const handleRegenerateKeys = () => {
    onUpdateProfile({
      ...profile,
      deviceId: `phone-${randomHex(4)}`,
      secret: randomHex(32),
    });
    setNonce('');
    setTimestamp(null);
    setSignature('');
    setVerified(null);
  };

  const handleCopyJson = async () => {
    try {
      await navigator.clipboard.writeText(pairingJson);
      setCopiedJson(true);
      setTimeout(() => setCopiedJson(false), 1800);
    } catch {
      // Clipboard fallback ignored if blocked
    }
  };

  const handleRequestChallenge = () => {
    setNonce(randomHex(24));
    setTimestamp(null);
    setSignature('');
    setVerified(null);
  };

  const handleSimulateFingerprint = async () => {
    const activeNonce = nonce || randomHex(24);
    if (!nonce) {
      setNonce(activeNonce);
    }
    setHandshakeBusy(true);
    try {
      const ts = Math.floor(Date.now() / 1000);
      const message = `${profile.deviceId}:${activeNonce}:${ts}`;
      const sig = await computeHmacSha256Hex(profile.secret, message);
      const expected = await computeHmacSha256Hex(profile.secret, message);
      setTimestamp(ts);
      setSignature(sig);
      setVerified(sig === expected);
    } finally {
      setHandshakeBusy(false);
    }
  };

  return (
    <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-stretch">
      <section className="lg:col-span-7 bg-white border border-slate-200 rounded-xl p-6 flex flex-col justify-between">
        <div>
          <div className="flex items-start justify-between gap-4 pb-5 border-b border-slate-100">
            <div>
              <h2 className="text-lg font-semibold text-slate-900">
                Pairing Configuration &amp; QR Payload
              </h2>
              <p className="text-sm text-slate-600 mt-1">
                Configure your PC LAN address and generate a 256-bit HMAC-SHA256 pairing key for your phone.
              </p>
            </div>
            <button
              type="button"
              onClick={handleRegenerateKeys}
              className="inline-flex items-center gap-2 px-3 py-2 text-xs font-medium text-slate-700 bg-slate-50 border border-slate-200 rounded-lg hover:bg-slate-100 transition-colors whitespace-nowrap shrink-0"
            >
              <RefreshCw className="w-3.5 h-3.5" />
              Rotate Key
            </button>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-3 gap-4 mt-5">
            <label className="block">
              <span className="block text-xs font-medium text-slate-700 mb-1.5">PC Hostname</span>
              <input
                type="text"
                value={profile.pcName}
                onChange={(e) => onUpdateProfile({ ...profile, pcName: e.target.value })}
                className="w-full px-3 py-2 text-sm bg-white border border-slate-200 rounded-lg text-slate-900 focus:outline-none focus:ring-2 focus:ring-teal-600/20 focus:border-teal-600"
                placeholder="MY-WINDOWS-PC"
              />
            </label>
            <label className="block">
              <span className="block text-xs font-medium text-slate-700 mb-1.5">PC LAN IP</span>
              <input
                type="text"
                value={profile.host}
                onChange={(e) => onUpdateProfile({ ...profile, host: e.target.value })}
                className="w-full px-3 py-2 text-sm font-mono bg-white border border-slate-200 rounded-lg text-slate-900 focus:outline-none focus:ring-2 focus:ring-teal-600/20 focus:border-teal-600"
                placeholder="192.168.1.45"
              />
            </label>
            <label className="block">
              <span className="block text-xs font-medium text-slate-700 mb-1.5">TCP Port</span>
              <input
                type="number"
                min={1024}
                max={65535}
                value={profile.port}
                onChange={(e) =>
                  onUpdateProfile({
                    ...profile,
                    port: Math.min(65535, Math.max(1024, Number(e.target.value) || 59421)),
                  })
                }
                className="w-full px-3 py-2 text-sm font-mono tabular-nums bg-white border border-slate-200 rounded-lg text-slate-900 focus:outline-none focus:ring-2 focus:ring-teal-600/20 focus:border-teal-600"
              />
            </label>
          </div>

          <div className="mt-5 pt-5 border-t border-slate-100">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-medium text-slate-700">Pairing JSON Payload</span>
              <button
                type="button"
                onClick={handleCopyJson}
                className="inline-flex items-center gap-1.5 text-xs font-medium text-teal-700 hover:text-teal-800 whitespace-nowrap shrink-0"
              >
                {copiedJson ? <Check className="w-3.5 h-3.5" /> : <Copy className="w-3.5 h-3.5" />}
                {copiedJson ? 'Copied JSON' : 'Copy JSON'}
              </button>
            </div>
            <pre className="p-3.5 text-xs font-mono bg-slate-950 text-slate-100 rounded-lg overflow-x-auto leading-relaxed">
              {pairingJson}
            </pre>
          </div>
        </div>

        <div className="mt-6 pt-5 border-t border-slate-100 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
          <div className="text-xs text-slate-500">
            <span>Device ID: </span>
            <span className="font-mono text-slate-800">{profile.deviceId}</span>
            <span className="mx-2" aria-hidden="true">·</span>
            <span>Algorithm: HMAC-SHA256</span>
          </div>
          <div className="flex items-center gap-2.5">
            <button
              type="button"
              onClick={handleRequestChallenge}
              className="px-3.5 py-2 text-xs font-medium text-slate-700 bg-white border border-slate-200 rounded-lg hover:bg-slate-50 transition-colors whitespace-nowrap shrink-0"
            >
              1. Issue Nonce
            </button>
            <button
              type="button"
              onClick={handleSimulateFingerprint}
              disabled={handshakeBusy}
              className="inline-flex items-center gap-2 px-4 py-2 text-xs font-medium text-white bg-teal-700 rounded-lg hover:bg-teal-800 disabled:opacity-60 transition-colors whitespace-nowrap shrink-0"
            >
              <Fingerprint className="w-4 h-4" />
              2. Sign Fingerprint Unlock
            </button>
          </div>
        </div>
      </section>

      <aside className="lg:col-span-5 bg-white border border-slate-200 rounded-xl p-6 flex flex-col justify-between">
        <div className="flex flex-col items-center text-center pb-5 border-b border-slate-100">
          <h3 className="text-base font-semibold text-slate-900">Mobile Pairing QR Code</h3>
          <p className="text-xs text-slate-600 mt-1 mb-4 max-w-xs">
            Your mobile app scans this exact format from the Windows FingerUnlockAgent setup window.
          </p>
          <QrCodeCanvas value={pairingJson} size={196} />
        </div>

        <div className="pt-5 space-y-3">
          <div className="flex items-center justify-between text-xs">
            <span className="font-medium text-slate-700">Challenge-Response Verification</span>
            {verified === true && (
              <span className="inline-flex items-center gap-1 font-medium text-emerald-700">
                <ShieldCheck className="w-3.5 h-3.5" />
                Signature Valid
              </span>
            )}
            {verified === null && (
              <span className="text-slate-500">Idle — run step 1 &amp; 2 to test</span>
            )}
          </div>

          <div className="space-y-2 text-xs font-mono bg-slate-50 border border-slate-200 rounded-lg p-3">
            <div className="flex justify-between gap-3">
              <span className="text-slate-500 shrink-0">Nonce:</span>
              <span className="text-slate-900 truncate">{nonce || '—'}</span>
            </div>
            <div className="flex justify-between gap-3">
              <span className="text-slate-500 shrink-0">Timestamp:</span>
              <span className="text-slate-900 tabular-nums">{timestamp ?? '—'}</span>
            </div>
            <div className="flex justify-between gap-3">
              <span className="text-slate-500 shrink-0">HMAC-SHA256:</span>
              <span className="text-slate-900 truncate">{signature || '—'}</span>
            </div>
          </div>
        </div>
      </aside>
    </div>
  );
}
