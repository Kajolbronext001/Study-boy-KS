import type { ReadingMode, ReaderSettings } from '../types/studyZone';

export interface RGB {
  r: number;
  g: number;
  b: number;
}

export interface ColorEffectOptions {
  mode: ReadingMode;
  brightness: number; // 50..180 (100 = neutral)
  contrast: number; // 50..180 (100 = neutral)
  inversionIntensity: number; // 0..100
  colorIntensity: number; // 0..100 (saturation / tint strength)
  customBackground: string;
  customText: string;
}

export const READING_MODE_META: Record<
  ReadingMode,
  { label: string; shortLabel: string; description: string; canvasBackdrop: string }
> = {
  original: {
    label: 'Original Color',
    shortLabel: 'Original',
    description: 'True unaltered page rendering.',
    canvasBackdrop: '#ffffff',
  },
  pureDark: {
    label: 'Pure Dark Mode',
    shortLabel: 'Pure Dark',
    description: 'Pitch-black background with crisp white ink across text and images.',
    canvasBackdrop: '#000000',
  },
  eyeProtection: {
    label: 'Eye Protection',
    shortLabel: 'Eye Care',
    description: 'Warm low-blue-light paper tone to reduce eye strain.',
    canvasBackdrop: '#efe6cf',
  },
  fullInvert: {
    label: 'Full Color Inversion',
    shortLabel: 'Invert All',
    description: 'Inverts every pixel on the entire page, including scanned photos and charts.',
    canvasBackdrop: '#0b0d11',
  },
  sepia: {
    label: 'Sepia Mode',
    shortLabel: 'Sepia',
    description: 'Balanced archival parchment warmth for long reading sessions.',
    canvasBackdrop: '#f0e2c6',
  },
  grayscale: {
    label: 'Grayscale Mode',
    shortLabel: 'Grayscale',
    description: 'Distraction-free perceptual monochrome luminance.',
    canvasBackdrop: '#f4f4f4',
  },
  custom: {
    label: 'Custom Colors',
    shortLabel: 'Custom',
    description: 'Maps page brightness smoothly between your custom background and text.',
    canvasBackdrop: '#101826',
  },
};

export function clampByte(value: number): number {
  if (value <= 0) return 0;
  if (value >= 255) return 255;
  return Math.round(value);
}

export function hexToRgb(hex: string): RGB {
  const cleaned = hex.trim().replace(/^#/, '');
  if (cleaned.length === 3) {
    const r = parseInt(cleaned[0] + cleaned[0], 16);
    const g = parseInt(cleaned[1] + cleaned[1], 16);
    const b = parseInt(cleaned[2] + cleaned[2], 16);
    if (!Number.isNaN(r) && !Number.isNaN(g) && !Number.isNaN(b)) {
      return { r, g, b };
    }
  }
  if (cleaned.length === 6) {
    const r = parseInt(cleaned.slice(0, 2), 16);
    const g = parseInt(cleaned.slice(2, 4), 16);
    const b = parseInt(cleaned.slice(4, 6), 16);
    if (!Number.isNaN(r) && !Number.isNaN(g) && !Number.isNaN(b)) {
      return { r, g, b };
    }
  }
  return { r: 16, g: 24, b: 38 };
}

/**
 * Pure pixel-level color transform applied to a single RGBA pixel.
 * Works identically on vector PDF text, scanned pages, photographs, charts, and engravings.
 * Original document files are never modified.
 */
export function transformPixel(r: number, g: number, b: number, options: ColorEffectOptions): RGB {
  const invFactor = Math.max(0, Math.min(1, options.inversionIntensity / 100));
  const colorFactor = Math.max(0, Math.min(1.5, options.colorIntensity / 100));
  const brightFactor = Math.max(0.2, Math.min(2.2, options.brightness / 100));
  const contrastFactor = Math.max(0.2, Math.min(2.5, options.contrast / 100));

  let nr = r;
  let ng = g;
  let nb = b;

  // Step 1: Reading mode full-page pixel shader
  switch (options.mode) {
    case 'original':
      break;

    case 'fullInvert': {
      // Exact pixel inversion blended smoothly by inversionIntensity
      const ir = 255 - nr;
      const ig = 255 - ng;
      const ib = 255 - nb;
      nr = nr + (ir - nr) * invFactor;
      ng = ng + (ig - ng) * invFactor;
      nb = nb + (ib - nb) * invFactor;
      break;
    }

    case 'pureDark': {
      // Map white paper strictly to pure black (#000000) and dark ink to crisp white (#F4F6F8)
      // while preserving tonal separation on images and charts.
      const lum = (0.2126 * nr + 0.7152 * ng + 0.0722 * nb) / 255;
      const invertedR = 255 - nr;
      const invertedG = 255 - ng;
      const invertedB = 255 - nb;

      // Apply slight gamma push so off-white scanned paper collapses cleanly to pure black
      const darkTargetR = invertedR < 38 ? invertedR * 0.18 : invertedR * 0.98 + 4;
      const darkTargetG = invertedG < 38 ? invertedG * 0.18 : invertedG * 0.98 + 4;
      const darkTargetB = invertedB < 38 ? invertedB * 0.18 : invertedB * 0.98 + 6;

      // Push very bright paper pixels (> 0.92 luminance) directly to #000000
      if (lum > 0.92) {
        const push = (lum - 0.92) / 0.08;
        nr = nr + (darkTargetR * (1 - push) - nr) * invFactor;
        ng = ng + (darkTargetG * (1 - push) - ng) * invFactor;
        nb = nb + (darkTargetB * (1 - push) - nb) * invFactor;
      } else {
        nr = nr + (darkTargetR - nr) * invFactor;
        ng = ng + (darkTargetG - ng) * invFactor;
        nb = nb + (darkTargetB - nb) * invFactor;
      }
      break;
    }

    case 'eyeProtection': {
      // Soft amber warmth reducing blue channel energy while maintaining dark ink readability
      const wR = nr * 0.96 + 8;
      const wG = ng * 0.91 + 4;
      const wB = nb * 0.74;
      nr = nr + (wR - nr) * colorFactor;
      ng = ng + (wG - ng) * colorFactor;
      nb = nb + (wB - nb) * colorFactor;
      break;
    }

    case 'sepia': {
      const sR = 0.393 * nr + 0.769 * ng + 0.189 * nb;
      const sG = 0.349 * nr + 0.686 * ng + 0.168 * nb;
      const sB = 0.272 * nr + 0.534 * ng + 0.131 * nb;
      const blend = Math.min(1, colorFactor);
      nr = nr + (sR - nr) * blend;
      ng = ng + (sG - ng) * blend;
      nb = nb + (sB - nb) * blend;
      break;
    }

    case 'grayscale': {
      const luma = 0.2126 * nr + 0.7152 * ng + 0.0722 * nb;
      const blend = Math.min(1, colorFactor);
      nr = nr + (luma - nr) * blend;
      ng = ng + (luma - ng) * blend;
      nb = nb + (luma - nb) * blend;
      break;
    }

    case 'custom': {
      // Interpolate luminance between customText (dark ink) and customBackground (paper)
      const bg = hexToRgb(options.customBackground);
      const fg = hexToRgb(options.customText);
      const lum = (0.2126 * nr + 0.7152 * ng + 0.0722 * nb) / 255;
      const tR = fg.r + (bg.r - fg.r) * lum;
      const tG = fg.g + (bg.g - fg.g) * lum;
      const tB = fg.b + (bg.b - fg.b) * lum;
      const blend = Math.min(1, Math.max(0, invFactor));
      nr = nr + (tR - nr) * blend;
      ng = ng + (tG - ng) * blend;
      nb = nb + (tB - nb) * blend;
      break;
    }
  }

  // Step 2: Color saturation / intensity adjustment for non-monochrome modes
  if (
    options.mode !== 'grayscale' &&
    options.mode !== 'sepia' &&
    options.mode !== 'eyeProtection' &&
    Math.abs(colorFactor - 1) > 0.001
  ) {
    const gray = 0.2126 * nr + 0.7152 * ng + 0.0722 * nb;
    nr = gray + (nr - gray) * colorFactor;
    ng = gray + (ng - gray) * colorFactor;
    nb = gray + (nb - gray) * colorFactor;
  }

  // Step 3: Brightness
  nr *= brightFactor;
  ng *= brightFactor;
  nb *= brightFactor;

  // Step 4: Contrast around mid-gray (128)
  nr = (nr - 128) * contrastFactor + 128;
  ng = (ng - 128) * contrastFactor + 128;
  nb = (nb - 128) * contrastFactor + 128;

  return {
    r: clampByte(nr),
    g: clampByte(ng),
    b: clampByte(nb),
  };
}

/**
 * Applies full-page color transformation directly to RGBA buffer bytes in place.
 * Safe for both text and raster/scanned PDF image canvases.
 */
export function applyBufferColorEffect(data: Uint8ClampedArray, options: ColorEffectOptions): void {
  const isNeutral =
    options.mode === 'original' &&
    options.brightness === 100 &&
    options.contrast === 100 &&
    options.colorIntensity === 100;

  if (isNeutral) return;

  const len = data.length;
  for (let i = 0; i < len; i += 4) {
    const out = transformPixel(data[i], data[i + 1], data[i + 2], options);
    data[i] = out.r;
    data[i + 1] = out.g;
    data[i + 2] = out.b;
    // Preserve alpha channel data[i + 3]
  }
}

export function extractColorOptions(settings: ReaderSettings): ColorEffectOptions {
  return {
    mode: settings.readingMode,
    brightness: settings.brightness,
    contrast: settings.contrast,
    inversionIntensity: settings.inversionIntensity,
    colorIntensity: settings.colorIntensity,
    customBackground: settings.customBackground,
    customText: settings.customText,
  };
}

/**
 * Computes scroll pixels per second for auto-scroll levels 1..10.
 */
export function getScrollVelocityPxPerSec(level: number): number {
  const clamped = Math.max(1, Math.min(10, Math.round(level)));
  const velocities = [14, 24, 38, 56, 82, 118, 165, 225, 305, 420];
  return velocities[clamped - 1];
}

export function getPageBackdropColor(settings: ReaderSettings): string {
  if (settings.readingMode === 'custom') return settings.customBackground;
  return READING_MODE_META[settings.readingMode].canvasBackdrop;
}
