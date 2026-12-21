import test from 'node:test';
import assert from 'node:assert/strict';
import {
  applyBufferColorEffect,
  getScrollVelocityPxPerSec,
  hexToRgb,
  transformPixel,
} from './colorEngine';

const neutralBase = {
  brightness: 100,
  contrast: 100,
  inversionIntensity: 100,
  colorIntensity: 100,
  customBackground: '#101826',
  customText: '#e6edf7',
};

test('original neutral mode leaves pixel values untouched', () => {
  const out = transformPixel(120, 80, 210, { ...neutralBase, mode: 'original' });
  assert.deepEqual(out, { r: 120, g: 80, b: 210 });
});

test('fullInvert inverts every pixel including colorful scanned images', () => {
  const out = transformPixel(20, 100, 240, { ...neutralBase, mode: 'fullInvert', inversionIntensity: 100 });
  assert.deepEqual(out, { r: 235, g: 155, b: 15 });
});

test('fullInvert supports partial inversion intensity blending', () => {
  const out = transformPixel(0, 0, 0, { ...neutralBase, mode: 'fullInvert', inversionIntensity: 50 });
  assert.deepEqual(out, { r: 128, g: 128, b: 128 });
});

test('pureDark maps white scanned paper directly to pure black and dark ink to bright white', () => {
  const paper = transformPixel(255, 255, 255, { ...neutralBase, mode: 'pureDark' });
  assert.deepEqual(paper, { r: 0, g: 0, b: 0 });

  const ink = transformPixel(10, 10, 10, { ...neutralBase, mode: 'pureDark' });
  assert.ok(ink.r >= 240 && ink.g >= 240 && ink.b >= 240, `Expected near-white ink, got ${JSON.stringify(ink)}`);
});

test('grayscale produces equal RGB channels using perceptual luminance', () => {
  const out = transformPixel(255, 0, 0, { ...neutralBase, mode: 'grayscale' });
  assert.equal(out.r, out.g);
  assert.equal(out.g, out.b);
  assert.equal(out.r, 54);
});

test('eyeProtection reduces blue channel energy relative to red', () => {
  const out = transformPixel(240, 240, 240, { ...neutralBase, mode: 'eyeProtection' });
  assert.ok(out.b < out.g && out.g <= out.r);
});

test('custom mode maps white paper to customBackground and black ink to customText', () => {
  const bg = hexToRgb('#101826');
  const fg = hexToRgb('#e6edf7');
  assert.deepEqual(transformPixel(255, 255, 255, { ...neutralBase, mode: 'custom' }), bg);
  assert.deepEqual(transformPixel(0, 0, 0, { ...neutralBase, mode: 'custom' }), fg);
});

test('applyBufferColorEffect mutates RGB in place while preserving alpha channel', () => {
  const buf = new Uint8ClampedArray([10, 20, 30, 180, 255, 255, 255, 255]);
  applyBufferColorEffect(buf, { ...neutralBase, mode: 'fullInvert' });
  assert.deepEqual(Array.from(buf), [245, 235, 225, 180, 0, 0, 0, 255]);
});

test('scroll speed velocity scales strictly monotonically from level 1 to 10', () => {
  for (let i = 1; i < 10; i++) {
    assert.ok(getScrollVelocityPxPerSec(i + 1) > getScrollVelocityPxPerSec(i));
  }
});
