import express from 'express';
import path from 'path';
import { fileURLToPath } from 'url';
import { createServer as createViteServer } from 'vite';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

async function startServer() {
  const app = express();
  const PORT = Number(process.env.PORT) || 3000;

  app.use(express.json({ limit: '64kb' }));

  // Strictly opt-in translation endpoint (invoked only after explicit user consent in the UI).
  // Uses Google Translate's free public endpoint with zero paid API keys required.
  app.post('/api/translate', async (req, res) => {
    try {
      const { text, targetLang = 'bn', sourceLang = 'auto' } = req.body ?? {};
      if (typeof text !== 'string' || text.trim().length === 0) {
        res.status(400).json({ error: 'Please provide non-empty text to translate.' });
        return;
      }
      if (text.length > 4500) {
        res.status(400).json({ error: 'Text exceeds the 4,500 character translation limit per request.' });
        return;
      }

      const safeTarget = typeof targetLang === 'string' && /^[a-zA-Z-]{2,10}$/.test(targetLang) ? targetLang : 'en';
      const safeSource =
        typeof sourceLang === 'string' && (sourceLang === 'auto' || /^[a-zA-Z-]{2,10}$/.test(sourceLang))
          ? sourceLang
          : 'auto';

      const url = `https://translate.googleapis.com/translate_a/single?client=gtx&sl=${encodeURIComponent(
        safeSource
      )}&tl=${encodeURIComponent(safeTarget)}&dt=t&q=${encodeURIComponent(text.trim())}`;

      const upstream = await fetch(url, {
        headers: { Accept: 'application/json' },
        signal: AbortSignal.timeout(8000),
      });

      if (!upstream.ok) {
        res.status(502).json({ error: 'Google Translate returned a temporary error. Please try again.' });
        return;
      }

      const payload = (await upstream.json()) as unknown;
      if (!Array.isArray(payload) || !Array.isArray(payload[0])) {
        res.status(502).json({ error: 'Unexpected response format from translation service.' });
        return;
      }

      const segments = payload[0] as Array<unknown>;
      const translatedText = segments
        .map((seg) => (Array.isArray(seg) && typeof seg[0] === 'string' ? seg[0] : ''))
        .join('');
      const detectedLang = typeof payload[2] === 'string' ? payload[2] : safeSource;

      res.json({
        translatedText,
        detectedLang,
        targetLang: safeTarget,
      });
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Network error';
      res.status(503).json({
        error: `Online translation is unavailable right now (${msg}). All normal reading features continue offline.`,
      });
    }
  });

  if (process.env.NODE_ENV !== 'production') {
    const vite = await createViteServer({
      server: { middlewareMode: true },
      appType: 'spa',
    });
    app.use(vite.middlewares);
  } else {
    const distPath = path.resolve(__dirname, 'dist');
    app.use(express.static(distPath));
    app.get('*', (_req, res) => {
      res.sendFile(path.join(distPath, 'index.html'));
    });
  }

  app.listen(PORT, '0.0.0.0', () => {
    console.log(`Study Zone server running at http://localhost:${PORT}`);
  });
}

startServer().catch((err) => {
  console.error('Failed to start server:', err);
  process.exit(1);
});
