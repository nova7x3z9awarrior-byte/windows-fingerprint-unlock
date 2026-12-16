import { useState } from 'react';
import { ArrowRight, CheckCircle2, FolderGit2, LockKeyhole, Smartphone } from 'lucide-react';
import { BrandLogo } from './components/BrandLogo';
import { PairingSimulator, type PairingProfile } from './components/PairingSimulator';
import { MobileCodeView } from './components/MobileCodeView';
import { FilesInspector } from './components/FilesInspector';

type ActiveSection = 'overview' | 'pairing' | 'mobile' | 'files';

const INITIAL_PROFILE: PairingProfile = {
  pcName: 'WORKSTATION-PC',
  host: '192.168.1.45',
  port: 59421,
  deviceId: 'phone-7a9c2e1b',
  secret: '4d8f2c1b9e6a3074c5b2a8f19d0e4b6c7a2f1e8d9c0b3a4f5e6d7c8b9a0f1e2d',
};

const ARCHITECTURE_ROWS = [
  {
    component: 'FingerUnlockProvider.dll',
    layer: 'Windows LogonUI COM DLL',
    path: 'windows-unlock/CredentialProvider/',
    detail: 'C++17 Credential Provider (/MT static CRT) listening on Named Pipe \\\\.\\pipe\\FingerUnlockPipe (LocalSystem/Admin ACL).',
  },
  {
    component: 'FingerUnlockAgent.exe',
    layer: 'Solid WPF App + Service',
    path: 'windows-unlock/FingerUnlockAgent/',
    detail: '.NET 8 desktop app with Setup Guide, Live Diagnostics, DPAPI vault, 15s nonce, 30s skew check, and 5-try/60s IP rate lockout.',
  },
  {
    component: 'build-windows.yml',
    layer: 'GitHub Actions CI',
    path: '.github/workflows/build-windows.yml',
    detail: 'Runs automatically on windows-latest upon GitHub push to compile x64 DLL + EXE into FingerUnlock-Windows-x64.zip.',
  },
  {
    component: 'Mobile Biometric Client',
    layer: 'Android / RN / Flutter',
    path: 'Mobile SDK Tab',
    detail: 'Scans PC QR payload, prompts phone fingerprint, requests /challenge nonce, and signs /unlock with HMAC-SHA256.',
  },
];

export default function App() {
  const [activeTab, setActiveTab] = useState<ActiveSection>('overview');
  const [profile, setProfile] = useState<PairingProfile>(INITIAL_PROFILE);

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900 flex flex-col">
      {/* Top Bar Contract: 3 zones separated by gap-8 */}
      <header className="bg-white border-b border-slate-200 sticky top-0 z-20">
        <div className="max-w-6xl mx-auto px-6 h-16 flex items-center justify-between gap-8">
          <a
            href="#top"
            onClick={(e) => {
              e.preventDefault();
              setActiveTab('overview');
            }}
            className="inline-flex items-center gap-2.5 text-lg font-bold tracking-tight text-slate-900 whitespace-nowrap shrink-0"
          >
            <BrandLogo size={28} />
            <span>FingerUnlock Studio</span>
          </a>

          <nav className="hidden md:flex items-center gap-6 text-sm font-medium">
            <button
              type="button"
              onClick={() => setActiveTab('overview')}
              className={`py-1 transition-colors whitespace-nowrap shrink-0 ${
                activeTab === 'overview'
                  ? 'text-teal-700 underline underline-offset-8 decoration-2'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Overview
            </button>
            <button
              type="button"
              onClick={() => setActiveTab('pairing')}
              className={`py-1 transition-colors whitespace-nowrap shrink-0 ${
                activeTab === 'pairing'
                  ? 'text-teal-700 underline underline-offset-8 decoration-2'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Pairing Simulator
            </button>
            <button
              type="button"
              onClick={() => setActiveTab('mobile')}
              className={`py-1 transition-colors whitespace-nowrap shrink-0 ${
                activeTab === 'mobile'
                  ? 'text-teal-700 underline underline-offset-8 decoration-2'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Mobile SDK
            </button>
            <button
              type="button"
              onClick={() => setActiveTab('files')}
              className={`py-1 transition-colors whitespace-nowrap shrink-0 ${
                activeTab === 'files'
                  ? 'text-teal-700 underline underline-offset-8 decoration-2'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Windows Files
            </button>
          </nav>

          <div className="shrink-0">
            <button
              type="button"
              onClick={() => setActiveTab('files')}
              className="px-4 py-2 text-xs font-medium text-white bg-slate-900 rounded-lg hover:bg-slate-800 transition-colors whitespace-nowrap shrink-0"
            >
              Inspect Build Files
            </button>
          </div>
        </div>

        {/* Mobile compact tab strip */}
        <div className="md:hidden border-t border-slate-100 px-4 py-2 flex items-center gap-2 overflow-x-auto">
          {(['overview', 'pairing', 'mobile', 'files'] as const).map((tab) => (
            <button
              key={tab}
              type="button"
              onClick={() => setActiveTab(tab)}
              className={`px-3 py-1.5 text-xs font-medium rounded-md whitespace-nowrap shrink-0 ${
                activeTab === tab
                  ? 'bg-slate-900 text-white'
                  : 'text-slate-600 hover:bg-slate-100'
              }`}
            >
              {tab === 'overview'
                ? 'Overview'
                : tab === 'pairing'
                  ? 'Pairing Simulator'
                  : tab === 'mobile'
                    ? 'Mobile SDK'
                    : 'Windows Files'}
            </button>
          ))}
        </div>
      </header>

      <main id="top" className="flex-1 max-w-6xl w-full mx-auto px-6 py-8 space-y-8">
        {activeTab === 'overview' && (
          <>
            {/* Hero Summary Banner */}
            <section className="bg-white border border-slate-200 rounded-xl p-8">
              <div className="max-w-3xl">
                <div className="text-xs font-medium text-slate-500">
                  <span>Windows 10 &amp; 11 x64</span>
                  <span className="mx-2" aria-hidden="true">·</span>
                  <span>Wi-Fi Challenge-Response</span>
                  <span className="mx-2" aria-hidden="true">·</span>
                  <span>GitHub Actions Auto-Build</span>
                </div>
                <h1 className="text-3xl sm:text-4xl font-bold tracking-tight text-slate-900 mt-3 text-balance">
                  Unlock your Windows PC lock screen with your phone fingerprint
                </h1>
                <p className="text-base text-slate-600 mt-4 leading-relaxed">
                  Everything needed to compile <code className="text-sm text-slate-900 bg-slate-100 px-1.5 py-0.5 rounded">FingerUnlockAgent.exe</code> and{' '}
                  <code className="text-sm text-slate-900 bg-slate-100 px-1.5 py-0.5 rounded">FingerUnlockProvider.dll</code> is ready in this repository. Push to GitHub to build the Windows installer automatically, then pair your mobile app via QR code.
                </p>

                <div className="mt-6 flex flex-wrap items-center gap-3">
                  <button
                    type="button"
                    onClick={() => setActiveTab('pairing')}
                    className="inline-flex items-center gap-2 px-4 py-2.5 text-sm font-medium text-white bg-teal-700 rounded-lg hover:bg-teal-800 transition-colors whitespace-nowrap shrink-0"
                  >
                    Open Pairing Simulator
                    <ArrowRight className="w-4 h-4" />
                  </button>
                  <button
                    type="button"
                    onClick={() => setActiveTab('mobile')}
                    className="px-4 py-2.5 text-sm font-medium text-slate-700 bg-white border border-slate-200 rounded-lg hover:bg-slate-50 transition-colors whitespace-nowrap shrink-0"
                  >
                    Get Mobile App Code
                  </button>
                </div>
              </div>
            </section>

            {/* 3-Step Workflow */}
            <section className="grid grid-cols-1 md:grid-cols-3 gap-6">
              <div className="bg-white border border-slate-200 rounded-xl p-6">
                <FolderGit2 className="w-5 h-5 text-teal-700 mb-3" />
                <h2 className="text-base font-semibold text-slate-900">01. Push to GitHub</h2>
                <p className="text-sm text-slate-600 mt-2 leading-relaxed">
                  Use the GitHub button in AI Studio to sync this project. GitHub Actions immediately boots a{' '}
                  <span className="font-mono text-xs text-slate-800">windows-latest</span> runner and builds your{' '}
                  <span className="font-mono text-xs text-slate-800">.exe</span> and{' '}
                  <span className="font-mono text-xs text-slate-800">.dll</span>.
                </p>
              </div>

              <div className="bg-white border border-slate-200 rounded-xl p-6">
                <LockKeyhole className="w-5 h-5 text-teal-700 mb-3" />
                <h2 className="text-base font-semibold text-slate-900">02. Run install.bat First</h2>
                <p className="text-sm text-slate-600 mt-2 leading-relaxed">
                  Extract <span className="font-mono text-xs text-slate-800">FingerUnlock-Windows-x64.zip</span> and right-click{' '}
                  <span className="font-mono text-xs text-slate-800">install.bat</span> → Run as administrator. Never open{' '}
                  <span className="font-mono text-xs text-slate-800">FingerUnlockProvider.dll</span> manually—it installs automatically.
                </p>
              </div>

              <div className="bg-white border border-slate-200 rounded-xl p-6">
                <Smartphone className="w-5 h-5 text-teal-700 mb-3" />
                <h2 className="text-base font-semibold text-slate-900">03. Follow In-App Setup Guide</h2>
                <p className="text-sm text-slate-600 mt-2 leading-relaxed">
                  <span className="font-mono text-xs text-slate-800">FingerUnlockAgent.exe</span> opens with a built-in{' '}
                  <strong className="font-medium text-slate-900">Setup Guide</strong> tab, live system health checks, DPAPI password saving, and QR pairing for your phone.
                </p>
              </div>
            </section>

            {/* Architecture Table */}
            <section className="bg-white border border-slate-200 rounded-xl overflow-hidden">
              <div className="px-6 py-4 border-b border-slate-200 flex items-center justify-between">
                <div>
                  <h2 className="text-base font-semibold text-slate-900">System Components</h2>
                  <p className="text-xs text-slate-600 mt-0.5">
                    Complete PC, CI/CD, and mobile modules bundled in this workspace.
                  </p>
                </div>
                <span className="inline-flex items-center gap-1.5 text-xs font-medium text-emerald-700">
                  <CheckCircle2 className="w-4 h-4" />
                  Build Pipeline Ready
                </span>
              </div>

              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="border-b border-slate-200 bg-slate-50 text-xs font-medium text-slate-500">
                      <th className="py-3 px-6">Module</th>
                      <th className="py-3 px-6">Role</th>
                      <th className="py-3 px-6">Location</th>
                      <th className="py-3 px-6">Description</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 text-sm">
                    {ARCHITECTURE_ROWS.map((row) => (
                      <tr key={row.component} className="hover:bg-slate-50/70 transition-colors">
                        <td className="py-3.5 px-6 font-mono text-xs font-medium text-slate-900 whitespace-nowrap">
                          {row.component}
                        </td>
                        <td className="py-3.5 px-6 text-xs text-slate-700 whitespace-nowrap">
                          {row.layer}
                        </td>
                        <td className="py-3.5 px-6 font-mono text-xs text-slate-600 whitespace-nowrap">
                          {row.path}
                        </td>
                        <td className="py-3.5 px-6 text-xs text-slate-600 min-w-[260px]">
                          {row.detail}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </section>
          </>
        )}

        {activeTab === 'pairing' && (
          <PairingSimulator profile={profile} onUpdateProfile={setProfile} />
        )}

        {activeTab === 'mobile' && <MobileCodeView profile={profile} />}

        {activeTab === 'files' && <FilesInspector />}
      </main>

      <footer className="border-t border-slate-200 bg-white">
        <div className="max-w-6xl mx-auto px-6 py-4 flex flex-col sm:flex-row sm:items-center justify-between gap-2 text-xs text-slate-500">
          <span>FingerUnlock Studio</span>
          <span>Local LAN Challenge-Response · TCP Port 59421 · Windows DPAPI Protected</span>
        </div>
      </footer>
    </div>
  );
}
