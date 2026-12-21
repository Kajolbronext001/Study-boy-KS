import { useEffect, useState } from 'react';
import { Languages, Loader2, ScanText, ShieldCheck, X } from 'lucide-react';

interface TranslateModalProps {
  open: boolean;
  initialText: string;
  isScannedPage: boolean;
  consentGranted: boolean;
  onGrantConsent: (granted: boolean) => void;
  onClose: () => void;
}

const TARGET_LANGUAGES = [
  { code: 'bn', label: 'Bengali (বাংলা)' },
  { code: 'en', label: 'English' },
  { code: 'hi', label: 'Hindi (हिन्दी)' },
  { code: 'ar', label: 'Arabic (العربية)' },
  { code: 'es', label: 'Spanish' },
  { code: 'fr', label: 'French' },
  { code: 'de', label: 'German' },
  { code: 'ja', label: 'Japanese' },
  { code: 'zh-CN', label: 'Chinese (Simplified)' },
];

export function TranslateModal({
  open,
  initialText,
  isScannedPage,
  consentGranted,
  onGrantConsent,
  onClose,
}: TranslateModalProps) {
  const [sourceText, setSourceText] = useState(initialText);
  const [targetLang, setTargetLang] = useState('bn');
  const [translated, setTranslated] = useState('');
  const [detectedLang, setDetectedLang] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [rememberChoice, setRememberChoice] = useState(consentGranted);
  const [sessionApproved, setSessionApproved] = useState(consentGranted);

  useEffect(() => {
    if (open) {
      setSourceText(initialText);
      setTranslated('');
      setError(null);
      setDetectedLang('');
      setSessionApproved(consentGranted);
    }
  }, [open, initialText, consentGranted]);

  if (!open) return null;

  const executeTranslate = async () => {
    const trimmed = sourceText.trim();
    if (!trimmed) {
      setError('Paste or enter a sentence from the page to translate.');
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const res = await fetch('/api/translate', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ text: trimmed, targetLang, sourceLang: 'auto' }),
      });
      const data = (await res.json()) as {
        translatedText?: string;
        detectedLang?: string;
        error?: string;
      };
      if (!res.ok) {
        setError(data.error ?? 'Translation request failed.');
      } else {
        setTranslated(data.translatedText ?? '');
        setDetectedLang(data.detectedLang ?? '');
      }
    } catch {
      setError('Unable to reach online translation right now. All reading features remain offline.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 bg-slate-950/40 backdrop-blur-sm flex items-center justify-center p-4"
      onClick={onClose}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="translate-dialog-title"
        onClick={(e) => e.stopPropagation()}
        className="acrylic-elevated rounded-2xl w-full max-w-xl p-6 animate-modal-in max-h-[90vh] overflow-y-auto"
      >
        <div className="flex items-start justify-between gap-4">
          <div className="flex items-center gap-2.5">
            <Languages className="w-5 h-5 text-[#0067c0] dark:text-[#4cc2ff] shrink-0" />
            <div>
              <h2 id="translate-dialog-title" className="text-[17px] font-semibold text-slate-950 dark:text-white">
                Optional Google Translate
              </h2>
              <p className="text-[12.5px] text-slate-500 dark:text-slate-400">
                Offline by default · Uses internet only when you approve
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="Close translation dialog"
            className="p-1.5 rounded-lg text-slate-500 hover:text-slate-900 dark:hover:text-white hover:bg-slate-900/6 dark:hover:bg-white/8"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Consent Gate — must explicitly approve BEFORE any text is transmitted */}
        {!sessionApproved ? (
          <div className="mt-5 p-4 rounded-xl bg-white/70 dark:bg-white/5 border border-slate-900/10 dark:border-white/10">
            <div className="flex items-start gap-3">
              <ShieldCheck className="w-5 h-5 text-[#0067c0] dark:text-[#4cc2ff] shrink-0 mt-0.5" />
              <div className="text-[13.5px] text-slate-700 dark:text-slate-300 leading-relaxed">
                <p className="font-semibold text-slate-900 dark:text-white">
                  Permission required before sending text online
                </p>
                <p className="mt-1">
                  Study Zone keeps your books completely offline. Only the text snippet you confirm below will be sent to Google Translate when you press Translate. No paid API key is required.
                </p>
              </div>
            </div>

            <label className="mt-4 flex items-center gap-2 text-[13px] text-slate-700 dark:text-slate-300 cursor-pointer">
              <input
                type="checkbox"
                checked={rememberChoice}
                onChange={(e) => setRememberChoice(e.target.checked)}
                className="rounded border-slate-400"
              />
              Remember my permission on this device
            </label>

            <div className="mt-4 flex justify-end gap-2">
              <button
                type="button"
                onClick={onClose}
                className="px-3.5 py-2 rounded-lg text-[13px] font-medium text-slate-600 dark:text-slate-300 hover:bg-slate-900/6 dark:hover:bg-white/8"
              >
                Keep Offline
              </button>
              <button
                type="button"
                onClick={() => {
                  setSessionApproved(true);
                  if (rememberChoice) onGrantConsent(true);
                }}
                className="px-4 py-2 rounded-lg text-[13px] font-semibold bg-[#0067c0] dark:bg-[#4cc2ff] text-white dark:text-slate-950"
              >
                Allow Translation
              </button>
            </div>
          </div>
        ) : (
          <div className="mt-5 flex flex-col gap-4">
            {isScannedPage && (
              <div className="flex items-start gap-2.5 p-3 rounded-xl bg-amber-50/90 dark:bg-amber-950/35 border border-amber-300/70 dark:border-amber-700/50 text-[12.5px] text-amber-950 dark:text-amber-100">
                <ScanText className="w-4 h-4 shrink-0 mt-0.5 text-amber-600 dark:text-amber-400" />
                <p>
                  This looks like a scanned image page. The native Windows 11 C# version supports optional local Windows Media OCR offline; here you can paste any text snippet directly below.
                </p>
              </div>
            )}

            <label className="flex flex-col gap-1.5">
              <span className="text-[12.5px] font-medium text-slate-600 dark:text-slate-300">
                Text to translate (max 4,500 characters)
              </span>
              <textarea
                rows={4}
                value={sourceText}
                onChange={(e) => setSourceText(e.target.value)}
                placeholder="Select text on a page or paste a passage here..."
                className="w-full p-3 rounded-xl text-[13.5px] bg-white/85 dark:bg-slate-900/70 border border-slate-900/12 dark:border-white/12 text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-2 focus:ring-[#0067c0]/40 resize-y"
              />
            </label>

            <div className="flex flex-wrap items-center justify-between gap-3">
              <label className="flex items-center gap-2 text-[13px] text-slate-700 dark:text-slate-300">
                <span>Translate to</span>
                <select
                  value={targetLang}
                  onChange={(e) => setTargetLang(e.target.value)}
                  className="h-9 px-2.5 rounded-lg bg-white dark:bg-slate-900 border border-slate-900/12 dark:border-white/12 text-slate-900 dark:text-white text-[13px]"
                >
                  {TARGET_LANGUAGES.map((l) => (
                    <option key={l.code} value={l.code}>
                      {l.label}
                    </option>
                  ))}
                </select>
              </label>

              <div className="flex items-center gap-2">
                {consentGranted && (
                  <button
                    type="button"
                    onClick={() => {
                      onGrantConsent(false);
                      setSessionApproved(false);
                    }}
                    className="text-[12px] text-slate-500 hover:text-slate-800 dark:hover:text-slate-200"
                  >
                    Revoke permission
                  </button>
                )}
                <button
                  type="button"
                  disabled={loading}
                  onClick={() => void executeTranslate()}
                  className="flex items-center gap-2 px-4 py-2 rounded-lg text-[13px] font-semibold bg-[#0067c0] hover:bg-[#0055a0] dark:bg-[#4cc2ff] dark:hover:bg-[#70d0ff] text-white dark:text-slate-950 disabled:opacity-60"
                >
                  {loading && <Loader2 className="w-4 h-4 animate-spin" />}
                  Translate
                </button>
              </div>
            </div>

            {error && (
              <p className="text-[13px] text-rose-700 dark:text-rose-300 bg-rose-50 dark:bg-rose-950/40 px-3 py-2.5 rounded-lg border border-rose-200 dark:border-rose-800/50">
                {error}
              </p>
            )}

            {translated && (
              <div className="p-4 rounded-xl bg-white/80 dark:bg-slate-900/75 border border-slate-900/10 dark:border-white/10">
                <p className="text-[11.5px] font-medium text-slate-500 dark:text-slate-400 mb-1.5">
                  Translation result {detectedLang ? `· Detected: ${detectedLang}` : ''}
                </p>
                <p className="text-[14.5px] text-slate-900 dark:text-slate-100 leading-relaxed whitespace-pre-wrap">
                  {translated}
                </p>
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  );
}
