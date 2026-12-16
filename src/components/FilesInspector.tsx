import { useState } from 'react';
import { Check, Copy, FileCode2 } from 'lucide-react';
import { WINDOWS_REPO_FILES, type RepoFileSpec } from '../data/windowsFiles';

export function FilesInspector() {
  const [selected, setSelected] = useState<RepoFileSpec>(WINDOWS_REPO_FILES[0]);
  const [copied, setCopied] = useState(false);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(selected.snippet);
      setCopied(true);
      setTimeout(() => setCopied(false), 1800);
    } catch {
      // Ignore clipboard failure
    }
  };

  return (
    <section className="bg-white border border-slate-200 rounded-xl overflow-hidden grid grid-cols-1 lg:grid-cols-12">
      <div className="lg:col-span-4 border-b lg:border-b-0 lg:border-r border-slate-200 bg-slate-50/70 p-4">
        <div className="px-2 pb-3 border-b border-slate-200">
          <h2 className="text-sm font-semibold text-slate-900">Windows &amp; GitHub Build Files</h2>
          <p className="text-xs text-slate-600 mt-0.5">
            Included in this repository when pushed to GitHub.
          </p>
        </div>

        <div className="mt-3 space-y-1">
          {WINDOWS_REPO_FILES.map((file) => {
            const active = file.path === selected.path;
            return (
              <button
                key={file.path}
                type="button"
                onClick={() => setSelected(file)}
                className={`w-full text-left px-3 py-2.5 rounded-lg transition-colors flex items-start gap-2.5 ${
                  active
                    ? 'bg-white border border-slate-200 text-slate-900 shadow-xs'
                    : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900 border border-transparent'
                }`}
              >
                <FileCode2 className="w-4 h-4 mt-0.5 shrink-0 text-slate-500" />
                <div className="min-w-0">
                  <div className="text-xs font-mono truncate">{file.path}</div>
                  <div className="text-xs text-slate-500 mt-0.5">{file.role}</div>
                </div>
              </button>
            );
          })}
        </div>
      </div>

      <div className="lg:col-span-8 p-6 flex flex-col justify-between">
        <div>
          <div className="flex items-start justify-between gap-4 pb-4 border-b border-slate-100">
            <div className="min-w-0">
              <div className="text-sm font-mono font-medium text-slate-900 truncate">{selected.path}</div>
              <p className="text-xs text-slate-600 mt-1">{selected.summary}</p>
            </div>
            <button
              type="button"
              onClick={handleCopy}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 bg-slate-50 border border-slate-200 rounded-lg hover:bg-slate-100 transition-colors whitespace-nowrap shrink-0"
            >
              {copied ? <Check className="w-3.5 h-3.5" /> : <Copy className="w-3.5 h-3.5" />}
              {copied ? 'Copied' : 'Copy Snippet'}
            </button>
          </div>

          <pre className="mt-4 p-4 text-xs font-mono bg-slate-950 text-slate-100 rounded-lg overflow-x-auto leading-relaxed">
            {selected.snippet}
          </pre>
        </div>

        <div className="mt-4 pt-3 border-t border-slate-100 text-xs text-slate-500">
          <span>Target: Windows 10 / 11 x64</span>
          <span className="mx-2" aria-hidden="true">·</span>
          <span>Artifact: FingerUnlock-Windows-x64.zip</span>
        </div>
      </div>
    </section>
  );
}
