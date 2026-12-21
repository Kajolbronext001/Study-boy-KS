import type { SamplePageContent } from '../types/studyZone';
import { applyBufferColorEffect, type ColorEffectOptions } from './colorEngine';

const imageCache = new Map<string, HTMLImageElement>();

function loadImage(url: string): Promise<HTMLImageElement | null> {
  if (imageCache.has(url)) {
    const cached = imageCache.get(url)!;
    if (cached.complete) return Promise.resolve(cached);
  }
  return new Promise((resolve) => {
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.referrerPolicy = 'no-referrer';
    img.onload = () => {
      imageCache.set(url, img);
      resolve(img);
    };
    img.onerror = () => resolve(null);
    img.src = url;
  });
}

function wrapTextLines(
  ctx: CanvasRenderingContext2D,
  text: string,
  maxWidth: number
): string[] {
  const words = text.split(/\s+/);
  const lines: string[] = [];
  let current = '';

  for (const word of words) {
    const candidate = current ? `${current} ${word}` : word;
    if (ctx.measureText(candidate).width > maxWidth && current) {
      lines.push(current);
      current = word;
    } else {
      current = candidate;
    }
  }
  if (current) lines.push(current);
  return lines;
}

function drawWaveDiagram(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number) {
  // Paper plate background
  ctx.fillStyle = '#f6f8fb';
  ctx.fillRect(x, y, w, h);
  ctx.strokeStyle = '#cbd5e1';
  ctx.lineWidth = 1.5;
  ctx.strokeRect(x, y, w, h);

  // Subtle grid
  ctx.strokeStyle = '#e2e8f0';
  ctx.lineWidth = 1;
  for (let gx = x + 40; gx < x + w; gx += 40) {
    ctx.beginPath();
    ctx.moveTo(gx, y);
    ctx.lineTo(gx, y + h);
    ctx.stroke();
  }
  for (let gy = y + 32; gy < y + h; gy += 32) {
    ctx.beginPath();
    ctx.moveTo(x, gy);
    ctx.lineTo(x + w, gy);
    ctx.stroke();
  }

  // Axis
  const midY = y + h / 2;
  ctx.strokeStyle = '#475569';
  ctx.lineWidth = 1.5;
  ctx.beginPath();
  ctx.moveTo(x + 24, midY);
  ctx.lineTo(x + w - 24, midY);
  ctx.stroke();

  // Wave A
  ctx.strokeStyle = '#0067c0';
  ctx.lineWidth = 2.5;
  ctx.beginPath();
  for (let i = 0; i <= w - 48; i += 2) {
    const px = x + 24 + i;
    const py = midY - Math.sin((i / (w - 48)) * Math.PI * 6) * (h * 0.24);
    if (i === 0) ctx.moveTo(px, py);
    else ctx.lineTo(px, py);
  }
  ctx.stroke();

  // Wave B (shifted)
  ctx.strokeStyle = '#d97706';
  ctx.lineWidth = 2.2;
  ctx.beginPath();
  for (let i = 0; i <= w - 48; i += 2) {
    const px = x + 24 + i;
    const py = midY - Math.sin((i / (w - 48)) * Math.PI * 6 + 1.1) * (h * 0.2);
    if (i === 0) ctx.moveTo(px, py);
    else ctx.lineTo(px, py);
  }
  ctx.stroke();

  // Resultant dashed
  ctx.save();
  ctx.setLineDash([7, 5]);
  ctx.strokeStyle = '#0f766e';
  ctx.lineWidth = 2.5;
  ctx.beginPath();
  for (let i = 0; i <= w - 48; i += 2) {
    const t = (i / (w - 48)) * Math.PI * 6;
    const px = x + 24 + i;
    const py = midY - (Math.sin(t) * (h * 0.24) + Math.sin(t + 1.1) * (h * 0.2)) * 0.85;
    if (i === 0) ctx.moveTo(px, py);
    else ctx.lineTo(px, py);
  }
  ctx.stroke();
  ctx.restore();

  // Legend
  ctx.font = '600 13px "Plus Jakarta Sans", sans-serif';
  ctx.fillStyle = '#0067c0';
  ctx.fillText('— Wave E₁(x)', x + 26, y + 24);
  ctx.fillStyle = '#d97706';
  ctx.fillText('— Wave E₂(x)', x + 140, y + 24);
  ctx.fillStyle = '#0f766e';
  ctx.fillText('-- Superposition', x + 256, y + 24);
}

function drawBarChart(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number) {
  ctx.fillStyle = '#f8fafc';
  ctx.fillRect(x, y, w, h);
  ctx.strokeStyle = '#cbd5e1';
  ctx.lineWidth = 1.5;
  ctx.strokeRect(x, y, w, h);

  const items = [
    { label: 'Fused Silica', value: 94, color: '#0067c0' },
    { label: 'Crown BK7', value: 89, color: '#0284c7' },
    { label: 'Borosilicate', value: 82, color: '#0f766e' },
    { label: 'Light Flint', value: 74, color: '#d97706' },
    { label: 'Dense Flint', value: 61, color: '#b45309' },
  ];

  const padLeft = 48;
  const padBottom = 48;
  const padTop = 36;
  const chartW = w - padLeft - 32;
  const chartH = h - padBottom - padTop;

  // Grid lines
  ctx.strokeStyle = '#e2e8f0';
  ctx.fillStyle = '#64748b';
  ctx.font = '500 12px "JetBrains Mono", monospace';
  for (let pct = 0; pct <= 100; pct += 25) {
    const gy = y + padTop + chartH * (1 - pct / 100);
    ctx.beginPath();
    ctx.moveTo(x + padLeft, gy);
    ctx.lineTo(x + padLeft + chartW, gy);
    ctx.stroke();
    ctx.fillText(`${pct}`, x + 14, gy + 4);
  }

  const slotW = chartW / items.length;
  const barW = Math.min(64, slotW * 0.56);

  items.forEach((item, idx) => {
    const bx = x + padLeft + idx * slotW + (slotW - barW) / 2;
    const bh = (item.value / 100) * chartH;
    const by = y + padTop + chartH - bh;
    ctx.fillStyle = item.color;
    ctx.fillRect(bx, by, barW, bh);

    ctx.fillStyle = '#0f172a';
    ctx.font = '600 13px "JetBrains Mono", monospace';
    ctx.textAlign = 'center';
    ctx.fillText(`${item.value}%`, bx + barW / 2, by - 8);

    ctx.fillStyle = '#334155';
    ctx.font = '500 12px "Plus Jakarta Sans", sans-serif';
    ctx.fillText(item.label, bx + barW / 2, y + padTop + chartH + 22);
  });
  ctx.textAlign = 'left';
}

function drawOrbitDiagram(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number) {
  ctx.fillStyle = '#f5eedc';
  ctx.fillRect(x, y, w, h);
  ctx.strokeStyle = '#927955';
  ctx.lineWidth = 2;
  ctx.strokeRect(x + 6, y + 6, w - 12, h - 12);

  const cx = x + w / 2;
  const cy = y + h / 2;

  const radii = [
    { rx: 64, ry: 50, color: '#6b4f2a', planet: 'Mercury' },
    { rx: 112, ry: 82, color: '#5c4223', planet: 'Venus' },
    { rx: 168, ry: 114, color: '#3b2e1c', planet: 'Terra' },
    { rx: 226, ry: 142, color: '#78350f', planet: 'Mars' },
  ];

  radii.forEach((r, idx) => {
    ctx.strokeStyle = r.color;
    ctx.lineWidth = idx === 2 ? 2 : 1.2;
    ctx.beginPath();
    ctx.ellipse(cx, cy, Math.min(r.rx, w * 0.44), Math.min(r.ry, h * 0.4), -0.08, 0, Math.PI * 2);
    ctx.stroke();

    const angle = idx * 1.45 + 0.5;
    const px = cx + Math.cos(angle) * Math.min(r.rx, w * 0.44);
    const py = cy + Math.sin(angle) * Math.min(r.ry, h * 0.4);
    ctx.fillStyle = r.color;
    ctx.beginPath();
    ctx.arc(px, py, 6, 0, Math.PI * 2);
    ctx.fill();

    ctx.font = 'italic 13px "Lora", Georgia, serif';
    ctx.fillText(r.planet, px + 10, py + 4);
  });

  // Sun
  ctx.fillStyle = '#b45309';
  ctx.beginPath();
  ctx.arc(cx, cy, 16, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = '#fef3c7';
  ctx.font = '600 10px "Lora", Georgia, serif';
  ctx.textAlign = 'center';
  ctx.fillText('SOL', cx, cy + 3.5);
  ctx.textAlign = 'left';
}

function drawArchitectureGrid(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number) {
  ctx.fillStyle = '#f1f5f9';
  ctx.fillRect(x, y, w, h);
  ctx.strokeStyle = '#94a3b8';
  ctx.lineWidth = 1.5;
  ctx.strokeRect(x, y, w, h);

  const cols = [0.22, 0.38, 0.22, 0.18];
  let curX = x + 32;
  const innerW = w - 64;
  const innerH = h - 64;
  const topY = y + 32;

  cols.forEach((ratio, idx) => {
    const cw = innerW * ratio;
    ctx.fillStyle = idx % 2 === 1 ? '#e2e8f0' : '#ffffff';
    ctx.fillRect(curX, topY, cw - 8, innerH);
    ctx.strokeStyle = '#334155';
    ctx.lineWidth = 1.5;
    ctx.strokeRect(curX, topY, cw - 8, innerH);

    // Diagonal light ray
    if (idx === 1) {
      ctx.fillStyle = 'rgba(0, 103, 192, 0.14)';
      ctx.beginPath();
      ctx.moveTo(curX, topY);
      ctx.lineTo(curX + cw - 8, topY);
      ctx.lineTo(curX + cw - 8, topY + innerH * 0.65);
      ctx.lineTo(curX, topY + innerH * 0.9);
      ctx.closePath();
      ctx.fill();
    }

    ctx.fillStyle = '#475569';
    ctx.font = '500 11px "JetBrains Mono", monospace';
    ctx.fillText(`BAY 0${idx + 1}`, curX + 10, topY + innerH - 12);
    curX += cw;
  });
}

export async function renderSamplePageToCanvas(
  canvas: HTMLCanvasElement,
  page: SamplePageContent,
  totalPages: number,
  colorOptions: ColorEffectOptions,
  fontFamily: 'serif' | 'sans' = 'serif',
  scale = 1.0
): Promise<void> {
  const baseWidth = 820;
  const baseHeight = 1080;
  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  const pixelScale = Math.max(0.75, Math.min(2.2, scale)) * dpr;

  const targetW = Math.round(baseWidth * pixelScale);
  const targetH = Math.round(baseHeight * pixelScale);

  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }

  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  if (!ctx) return;

  ctx.save();
  ctx.scale(pixelScale, pixelScale);

  // Base crisp paper background (aged parchment tone for scanned plate folio)
  ctx.fillStyle = page.isScannedPlate ? '#faf6ec' : '#ffffff';
  ctx.fillRect(0, 0, baseWidth, baseHeight);

  // Subtle paper border hairline
  ctx.strokeStyle = page.isScannedPlate ? '#dfd3ba' : '#e8edf3';
  ctx.lineWidth = 1;
  ctx.strokeRect(0.5, 0.5, baseWidth - 1, baseHeight - 1);

  const marginX = 72;
  const contentW = baseWidth - marginX * 2;
  let cursorY = 58;

  // Running header
  ctx.fillStyle = '#64748b';
  ctx.font = '500 13px "Plus Jakarta Sans", sans-serif';
  ctx.fillText(page.runningHeader, marginX, cursorY);

  ctx.textAlign = 'right';
  ctx.font = '500 12px "JetBrains Mono", monospace';
  ctx.fillText(`${page.pageNumber} / ${totalPages}`, baseWidth - marginX, cursorY);
  ctx.textAlign = 'left';

  cursorY += 16;
  ctx.strokeStyle = page.isScannedPlate ? '#d6c5a3' : '#dce3ec';
  ctx.lineWidth = 1;
  ctx.beginPath();
  ctx.moveTo(marginX, cursorY);
  ctx.lineTo(baseWidth - marginX, cursorY);
  ctx.stroke();

  cursorY += 42;

  // Section Title
  if (page.sectionTitle) {
    ctx.fillStyle = '#0f172a';
    ctx.font = '700 28px "Plus Jakarta Sans", sans-serif';
    const titleLines = wrapTextLines(ctx, page.sectionTitle, contentW);
    for (const line of titleLines) {
      ctx.fillText(line, marginX, cursorY);
      cursorY += 36;
    }
    cursorY += 12;
  }

  // Body paragraphs
  const bodyFont =
    fontFamily === 'serif'
      ? '400 17.5px "Lora", Georgia, serif'
      : '400 16.5px "Plus Jakarta Sans", system-ui, sans-serif';
  ctx.font = bodyFont;
  ctx.fillStyle = '#1e293b';

  for (const para of page.paragraphs) {
    const lines = wrapTextLines(ctx, para, contentW);
    for (const line of lines) {
      if (cursorY > baseHeight - 96) break;
      ctx.fillText(line, marginX, cursorY);
      cursorY += 29;
    }
    cursorY += 14;
  }

  // Equation block
  if (page.equation && cursorY < baseHeight - 200) {
    cursorY += 6;
    ctx.fillStyle = '#f1f5f9';
    ctx.fillRect(marginX, cursorY, contentW, 56);
    ctx.strokeStyle = '#cbd5e1';
    ctx.lineWidth = 1;
    ctx.strokeRect(marginX, cursorY, contentW, 56);

    ctx.fillStyle = '#0f172a';
    ctx.font = '500 16px "JetBrains Mono", monospace';
    ctx.textAlign = 'center';
    ctx.fillText(page.equation, baseWidth / 2, cursorY + 34);
    ctx.textAlign = 'left';
    cursorY += 80;
  }

  // Figure / Photographic plate / Diagram
  if (page.figure && cursorY < baseHeight - 260) {
    const remaining = baseHeight - 108 - cursorY;
    const figH = Math.min(page.isScannedPlate ? 560 : 390, Math.max(240, remaining - 32));

    if (page.figure.imageUrl) {
      const img = await loadImage(page.figure.imageUrl);
      if (img) {
        ctx.fillStyle = '#f1f5f9';
        ctx.fillRect(marginX, cursorY, contentW, figH);

        // Aspect-fit / cover neatly inside plate frame
        const imgAspect = img.naturalWidth / Math.max(1, img.naturalHeight);
        const boxAspect = contentW / figH;
        let drawW = contentW;
        let drawH = figH;
        let drawX = marginX;
        let drawY = cursorY;

        if (page.isScannedPlate || Math.abs(imgAspect - 1) < 0.15) {
          if (imgAspect > boxAspect) {
            drawH = contentW / imgAspect;
            drawY = cursorY + (figH - drawH) / 2;
          } else {
            drawW = figH * imgAspect;
            drawX = marginX + (contentW - drawW) / 2;
          }
          ctx.drawImage(img, drawX, drawY, drawW, drawH);
        } else {
          // Cover crop neatly
          let sx = 0;
          let sy = 0;
          let sw = img.naturalWidth;
          let sh = img.naturalHeight;
          if (imgAspect > boxAspect) {
            sw = img.naturalHeight * boxAspect;
            sx = (img.naturalWidth - sw) / 2;
          } else {
            sh = img.naturalWidth / boxAspect;
            sy = (img.naturalHeight - sh) / 2;
          }
          ctx.drawImage(img, sx, sy, sw, sh, marginX, cursorY, contentW, figH);
        }

        ctx.strokeStyle = 'rgba(15, 23, 42, 0.12)';
        ctx.lineWidth = 1;
        ctx.strokeRect(marginX, cursorY, contentW, figH);
      }
    } else if (page.figure.type === 'wave') {
      drawWaveDiagram(ctx, marginX, cursorY, contentW, figH);
    } else if (page.figure.type === 'barChart') {
      drawBarChart(ctx, marginX, cursorY, contentW, figH);
    } else if (page.figure.type === 'orbit') {
      drawOrbitDiagram(ctx, marginX, cursorY, contentW, figH);
    } else if (page.figure.type === 'architectureGrid') {
      drawArchitectureGrid(ctx, marginX, cursorY, contentW, figH);
    }

    cursorY += figH + 22;
    ctx.fillStyle = '#475569';
    ctx.font = 'italic 13.5px "Lora", Georgia, serif';
    const capLines = wrapTextLines(ctx, page.figure.caption, contentW);
    for (const line of capLines) {
      ctx.fillText(line, marginX, cursorY);
      cursorY += 18;
    }
    cursorY += 14;
  }

  // Callout block
  if (page.callout && cursorY < baseHeight - 110) {
    ctx.font = '400 14px "Plus Jakarta Sans", sans-serif';
    const cLines = wrapTextLines(ctx, page.callout.body, contentW - 40);
    const boxH = Math.max(92, 52 + cLines.length * 21);
    if (cursorY + boxH < baseHeight - 54) {
      ctx.fillStyle = '#f1f5f9';
      ctx.fillRect(marginX, cursorY, contentW, boxH);
      ctx.strokeStyle = '#cbd5e1';
      ctx.lineWidth = 1;
      ctx.strokeRect(marginX, cursorY, contentW, boxH);

      ctx.fillStyle = '#0f172a';
      ctx.font = '600 14.5px "Plus Jakarta Sans", sans-serif';
      ctx.fillText(page.callout.title, marginX + 20, cursorY + 28);

      ctx.fillStyle = '#334155';
      ctx.font = '400 14px "Plus Jakarta Sans", sans-serif';
      let cy = cursorY + 52;
      for (const cl of cLines) {
        ctx.fillText(cl, marginX + 20, cy);
        cy += 21;
      }
    }
  }

  // Footer page mark
  ctx.fillStyle = '#94a3b8';
  ctx.font = '500 11.5px "JetBrains Mono", monospace';
  ctx.textAlign = 'center';
  ctx.fillText(`Study Zone Reader · Page ${page.pageNumber} of ${totalPages}`, baseWidth / 2, baseHeight - 36);
  ctx.textAlign = 'left';

  ctx.restore();

  // Apply FULL-PAGE PIXEL COLOR EFFECT across every pixel (text, photos, diagrams, scanned plates!)
  const imageData = ctx.getImageData(0, 0, targetW, targetH);
  applyBufferColorEffect(imageData.data, colorOptions);
  ctx.putImageData(imageData, 0, 0);
}
