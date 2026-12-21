import { useState } from 'react';
import { Check, Copy, Download, FileCode2, Info, MonitorCheck } from 'lucide-react';
import { downloadWin11SourceZip, WIN11_PACKAGE_FILES } from '../utils/win11Package';

export function WindowsPackageView() {
  const [selectedPath, setSelectedPath] = useState(WIN11_PACKAGE_FILES[0].path);
  const [copied, setCopied] = useState(false);
  const [downloading, setDownloading] = useState(false);

  const activeFile = WIN11_PACKAGE_FILES.find((f) => f.path === selectedPath) ?? WIN11_PACKAGE_FILES[0];

  const handleCopy = async () => {
    await navigator.clipboard.writeText(activeFile.content);
    setCopied(true);
    setTimeout(() => setCopied(false), 1800);
  };

  const handleDownload = async () => {
    setDownloading(true);
    try {
      await downloadWin11SourceZip();
    } finally {
      setDownloading(false);
    }
  };

  return (
    <div className="flex-1 h-full overflow-y-auto px-6 lg:px-10 py-6">
      <div className="max-w-[1180px] mx-auto flex flex-col gap-6 pb-12">
        {/* Header */}
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h1 className="text-[28px] font-bold tracking-tight text-slate-950 dark:text-white leading-tight">
              Windows 10 / 11 Desktop App &amp; EXE গাইড
            </h1>
            <p className="text-[13.5px] text-slate-600 dark:text-slate-400 mt-1">
              Windows 10, Windows 11 ও পরবর্তী Windows (64-bit) · Self-Contained .EXE · Real App Icon &amp; Native PDF
            </p>
          </div>
          <button
            type="button"
            disabled={downloading}
            onClick={() => void handleDownload()}
            className="accent-btn flex items-center gap-2 px-4 py-2.5 rounded-lg text-[13.5px] font-semibold shadow-sm whitespace-nowrap shrink-0"
          >
            <Download className="w-4 h-4 shrink-0" />
            {downloading ? 'ZIP তৈরি হচ্ছে…' : 'Download Source (.zip)'}
          </button>
        </div>

        {/* Compatibility Summary */}
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div className="acrylic-panel rounded-2xl p-5 flex items-start gap-3.5">
            <MonitorCheck className="w-5 h-5 accent-text shrink-0 mt-0.5" />
            <div>
              <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
                Setup Installer (Recommended · Win 10 / 11+)
              </h2>
              <p className="text-[13px] font-mono accent-text mt-1">StudyZone_Setup_Win10_11_x64.exe</p>
              <p className="text-[12.5px] text-slate-600 dark:text-slate-400 mt-1 leading-relaxed">
                Self-contained .NET 8 WPF ইনস্টলার — আলাদা .NET ইনস্টল করা লাগবে না। Study Zone আইকন, ডেস্কটপ শর্টকাট, ফাইল অ্যাসোসিয়েশন, Native Windows PDF ইঞ্জিন (Full Color Inversion সহ), EPUB, CBZ, FB2, HTML, RTF, TXT, MD সাপোর্ট।
              </p>
            </div>
          </div>

          <div className="acrylic-panel rounded-2xl p-5 flex items-start gap-3.5">
            <MonitorCheck className="w-5 h-5 accent-text shrink-0 mt-0.5" />
            <div>
              <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
                Portable Version (No Install Required)
              </h2>
              <p className="text-[13px] font-mono accent-text mt-1">StudyZone_Portable_Win10_11_x64.zip</p>
              <p className="text-[12.5px] text-slate-600 dark:text-slate-400 mt-1 leading-relaxed">
                ZIP আনজিপ করেই সরাসরি <strong>StudyZone.exe</strong> ডাবল-ক্লিক করে চালাতে পারবেন — Windows 10, Windows 11 এবং ভবিষ্যৎ 64-bit Windows-এ সম্পূর্ণ অফলাইনে চলে।
              </p>
            </div>
          </div>
        </div>

        {/* Honest transparent notice */}
        <div className="acrylic-panel rounded-2xl p-5 flex items-start gap-3.5">
          <Info className="w-5 h-5 accent-text shrink-0 mt-0.5" />
          <div className="text-[13.5px] text-slate-700 dark:text-slate-300 leading-relaxed space-y-1">
            <p className="font-semibold text-slate-900 dark:text-white">
              গুরুত্বপূর্ণ তথ্য (সৎ ব্যাখ্যা)
            </p>
            <p>
              এই ওয়েব প্রিভিউটি Linux সার্ভারে চলে, তাই এখানে সরাসরি Windows <span className="font-mono text-[12.5px]">.exe</span> কম্পাইল করা যায় না। নিচের <strong>সহজ বাংলা ধাপগুলো</strong> অনুসরণ করে GitHub-এ সম্পূর্ণ ফ্রিতে মাত্র ২-৩ মিনিটেই আপনার আসল <span className="font-mono text-[12.5px]">.exe</span> ইনস্টলার তৈরি ও ডাউনলোড করতে পারবেন—নিজের পিসিতে কিছু কম্পাইল করতে হবে না!
            </p>
          </div>
        </div>

        {/* Step-by-Step Bengali GitHub Guide */}
        <section className="acrylic-panel rounded-2xl p-6 flex flex-col gap-5">
          <h2 className="text-[18px] font-bold text-slate-950 dark:text-white">
            GitHub দিয়ে ফ্রি EXE ফাইল বানানোর Step-by-Step বাংলা গাইড
          </h2>

          <div className="p-4 rounded-xl bg-emerald-500/10 border border-emerald-500/25 text-[13.5px] leading-relaxed text-slate-800 dark:text-slate-100">
            <strong className="text-emerald-700 dark:text-emerald-300">সরাসরি GitHub Sync চালু আছে:</strong>{' '}
            এই প্রজেক্টের মূল ফোল্ডারেই এখন <span className="font-mono text-[12.5px]">windows-app/</span> এবং{' '}
            <span className="font-mono text-[12.5px]">.github/workflows/build-windows.yml</span> যুক্ত করা আছে। তাই আলাদা করে ZIP আপলোড না করেই AI Studio থেকে সরাসরি <strong>GitHub Sync</strong> করলে GitHub-এর <strong>Actions</strong> ও <strong>Releases</strong> ট্যাবে <strong>Setup .exe</strong> ও <strong>Portable .zip</strong> অটোমেটিক তৈরি হয়ে যাবে!
          </div>

          <div className="grid grid-cols-1 md:grid-cols-2 gap-4 text-[13.5px] leading-relaxed">
            <div className="p-4 rounded-xl bg-white/55 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <p className="text-[12px] font-mono font-semibold accent-text">ধাপ ১ · সোর্স ডাউনলোড করুন</p>
              <p className="mt-1.5 text-slate-800 dark:text-slate-200">
                উপরের নীল <strong>&quot;Download Source (.zip)&quot;</strong> বাটনে ক্লিক করে ZIP ফাইলটি নামান। ডাউনলোড হলে ফাইলটির ওপর Right-Click করে <strong>Extract All</strong> দিন।
              </p>
            </div>

            <div className="p-4 rounded-xl bg-white/55 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <p className="text-[12px] font-mono font-semibold accent-text">ধাপ ২ · GitHub অ্যাকাউন্ট খুলুন</p>
              <p className="mt-1.5 text-slate-800 dark:text-slate-200">
                ব্রাউজারে <strong>github.com</strong> ওপেন করুন। অ্যাকাউন্ট না থাকলে <strong>Sign up</strong> করে ফ্রি অ্যাকাউন্ট খুলুন, আর থাকলে <strong>Sign in</strong> করুন।
              </p>
            </div>

            <div className="p-4 rounded-xl bg-white/55 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <p className="text-[12px] font-mono font-semibold accent-text">ধাপ ৩ · নতুন Repository তৈরি করুন</p>
              <p className="mt-1.5 text-slate-800 dark:text-slate-200">
                ডান উপরের <strong>+</strong> চিহ্নে ক্লিক করে <strong>New repository</strong> সিলেক্ট করুন। Repository name দিন <span className="font-mono">study-zone</span>, Public সিলেক্ট করে নিচের সবুজ <strong>Create repository</strong> বাটনে ক্লিক করুন।
              </p>
            </div>

            <div className="p-4 rounded-xl bg-white/55 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <p className="text-[12px] font-mono font-semibold accent-text">ধাপ ৪ · সব ফাইল আপলোড করুন</p>
              <p className="mt-1.5 text-slate-800 dark:text-slate-200">
                পরের পেজে <strong>&quot;uploading an existing file&quot;</strong> লেখায় ক্লিক করুন। আনজিপ করা ফোল্ডারের ভেতরের সব ফাইল (অবশ্যই <strong>.github</strong> ফোল্ডারসহ!) টেনে এনে ছেড়ে দিন, তারপর নিচে <strong>Commit changes</strong> বাটনে ক্লিক করুন।
              </p>
            </div>

            <div className="p-4 rounded-xl bg-white/55 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <p className="text-[12px] font-mono font-semibold accent-text">ধাপ ৫ · Actions থেকে অটো বিল্ড দেখুন</p>
              <p className="mt-1.5 text-slate-800 dark:text-slate-200">
                উপরের মেনু বার থেকে <strong>Actions</strong> ট্যাবে ক্লিক করুন। দেখবেন <em>Build Study Zone Windows Installers</em> নিজে থেকেই চালু হয়েছে। ২-৩ মিনিট অপেক্ষা করলে হলুদ ঘূর্ণিটি <strong>সবুজ টিক চিহ্ন ✓</strong> হয়ে যাবে!
              </p>
            </div>

            <div className="p-4 rounded-xl bg-white/55 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <p className="text-[12px] font-mono font-semibold accent-text">ধাপ ৬ · EXE ডাউনলোড ও Windows-এ Install</p>
              <p className="mt-1.5 text-slate-800 dark:text-slate-200">
                সবুজ টিক দেওয়া রান-এর ওপর ক্লিক করে নিচে <strong>Artifacts</strong> অথবা ডান পাশের <strong>Releases</strong> অংশে যান। <strong>StudyZone_Setup_Win10_11_x64.exe</strong> ডাউনলোড করে ডাবল-ক্লিক করলেই ইনস্টল হয়ে যাবে!
              </p>
            </div>
          </div>

          <p className="text-[12.5px] text-slate-500 dark:text-slate-400">
            টিপস: যেহেতু এটি <strong>Self-Contained Windows 10/11+ x64</strong> বিল্ড, তাই আলাদা করে .NET Runtime ইনস্টল করতে হবে না—সরাসরি ইনস্টল করেই চালাতে পারবেন।
          </p>
        </section>

        {/* File Inspector */}
        <div className="acrylic-panel rounded-2xl overflow-hidden grid grid-cols-1 lg:grid-cols-[330px_1fr] min-h-[440px]">
          <div className="border-b lg:border-b-0 lg:border-r border-slate-900/8 dark:border-white/10 p-3 flex flex-col gap-1">
            <p className="px-2.5 py-1.5 text-[12px] font-semibold text-slate-500 dark:text-slate-400">
              Included Source Files ({WIN11_PACKAGE_FILES.length})
            </p>
            {WIN11_PACKAGE_FILES.map((file) => {
              const active = file.path === activeFile.path;
              return (
                <button
                  key={file.path}
                  type="button"
                  onClick={() => setSelectedPath(file.path)}
                  className={`flex items-center gap-2 px-2.5 py-2 rounded-lg text-left text-[12.5px] font-mono transition-colors ${
                    active
                      ? 'accent-active-bg font-semibold'
                      : 'text-slate-700 dark:text-slate-300 hover:bg-slate-900/5 dark:hover:bg-white/6'
                  }`}
                >
                  <FileCode2 className="w-3.5 h-3.5 shrink-0 opacity-75" />
                  <span className="truncate">{file.path}</span>
                </button>
              );
            })}
          </div>

          <div className="flex flex-col min-w-0">
            <div className="flex items-center justify-between gap-3 px-4 py-3 border-b border-slate-900/8 dark:border-white/10">
              <div className="min-w-0">
                <p className="text-[13px] font-mono font-semibold text-slate-900 dark:text-white truncate">
                  {activeFile.path}
                </p>
                <p className="text-[12px] text-slate-500 dark:text-slate-400 truncate mt-0.5">
                  {activeFile.description}
                </p>
              </div>
              <button
                type="button"
                onClick={() => void handleCopy()}
                className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-[12px] font-medium bg-slate-900/6 dark:bg-white/8 text-slate-800 dark:text-slate-100 hover:bg-slate-900/12 shrink-0 whitespace-nowrap"
              >
                {copied ? <Check className="w-3.5 h-3.5 text-emerald-600 dark:text-emerald-400" /> : <Copy className="w-3.5 h-3.5" />}
                {copied ? 'Copied' : 'Copy'}
              </button>
            </div>
            <pre className="flex-1 overflow-auto p-4 text-[12px] leading-relaxed font-mono bg-[#0b0f18] text-[#e2e8f0]">
              <code>{activeFile.content}</code>
            </pre>
          </div>
        </div>
      </div>
    </div>
  );
}
