import { ExternalLink, ShieldCheck } from 'lucide-react';
import { APP_IDENTITY } from '../types/studyZone';

export function AboutView() {
  return (
    <div className="flex-1 h-full overflow-y-auto px-6 lg:px-10 py-8">
      <div className="max-w-[760px] mx-auto flex flex-col gap-6 pb-12">
        {/* Identity Hero */}
        <section className="acrylic-panel rounded-2xl p-8 flex flex-col sm:flex-row items-center sm:items-start gap-6 text-center sm:text-left">
          <img
            src={APP_IDENTITY.iconPath}
            alt="Study Zone application icon"
            referrerPolicy="no-referrer"
            className="w-24 h-24 rounded-2xl object-cover shadow-lg shrink-0"
          />
          <div>
            <h1 className="text-[30px] font-bold tracking-tight text-slate-950 dark:text-white leading-tight">
              {APP_IDENTITY.name}
            </h1>
            <p className="text-[15px] text-slate-600 dark:text-slate-300 mt-1">
              {APP_IDENTITY.tagline}
            </p>
            <p className="text-[13.5px] text-slate-600 dark:text-slate-400 mt-3 leading-relaxed max-w-xl">
              Crafted for calm, uninterrupted study across PDF, EPUB, TXT, RTF, HTML, and FB2 documents with pixel-accurate full-page color inversion, smooth reading controls, and local offline storage.
            </p>
          </div>
        </section>

        {/* Creator Credits */}
        <section className="acrylic-panel rounded-2xl p-6">
          <h2 className="text-[16px] font-semibold text-slate-900 dark:text-white mb-4">
            Creator &amp; Contact
          </h2>
          <dl className="divide-y divide-slate-900/6 dark:divide-white/8 text-[14px]">
            <div className="py-3 flex flex-wrap items-center justify-between gap-2">
              <dt className="text-slate-500 dark:text-slate-400">Created by</dt>
              <dd className="font-semibold text-slate-900 dark:text-white">{APP_IDENTITY.creator}</dd>
            </div>
            <div className="py-3 flex flex-wrap items-center justify-between gap-2">
              <dt className="text-slate-500 dark:text-slate-400">App Developer</dt>
              <dd className="font-semibold text-slate-900 dark:text-white">{APP_IDENTITY.developer}</dd>
            </div>
            <div className="py-3 flex flex-wrap items-center justify-between gap-2">
              <dt className="text-slate-500 dark:text-slate-400">Facebook</dt>
              <dd>
                <a
                  href={APP_IDENTITY.facebook}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="inline-flex items-center gap-1.5 font-medium accent-text hover:underline"
                >
                  facebook.com/kajol.bro100
                  <ExternalLink className="w-3.5 h-3.5" />
                </a>
              </dd>
            </div>
            <div className="py-3 flex flex-wrap items-center justify-between gap-2">
              <dt className="text-slate-500 dark:text-slate-400">TikTok</dt>
              <dd>
                <a
                  href={APP_IDENTITY.tiktokUrl}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="inline-flex items-center gap-1.5 font-medium accent-text hover:underline"
                >
                  {APP_IDENTITY.tiktok}
                  <ExternalLink className="w-3.5 h-3.5" />
                </a>
              </dd>
            </div>
            <div className="py-3 flex flex-wrap items-center justify-between gap-2">
              <dt className="text-slate-500 dark:text-slate-400">Telegram</dt>
              <dd>
                <a
                  href={APP_IDENTITY.telegramUrl}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="inline-flex items-center gap-1.5 font-medium accent-text hover:underline"
                >
                  {APP_IDENTITY.telegram}
                  <ExternalLink className="w-3.5 h-3.5" />
                </a>
              </dd>
            </div>
          </dl>
        </section>

        {/* Strict Reading-Only Privacy Promise */}
        <section className="acrylic-panel rounded-2xl p-6 flex items-start gap-4">
          <ShieldCheck className="w-6 h-6 accent-text shrink-0 mt-0.5" />
          <div className="text-[13.5px] text-slate-700 dark:text-slate-300 leading-relaxed space-y-2">
            <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
              Strictly Reading-Only &amp; Offline-First
            </h2>
            <p>
              Study Zone intentionally excludes PDF editing, annotations, drawing, signatures, merging, splitting, conversion, advertisements, analytics, and background services.
            </p>
            <p>
              Bookmarks, reading positions, library metadata, and visual settings are stored strictly locally. Online connectivity is never used unless you explicitly approve a Google Translate request.
            </p>
          </div>
        </section>
      </div>
    </div>
  );
}
