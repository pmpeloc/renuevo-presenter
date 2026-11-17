import { expect, test } from 'vitest';
import { fitFontSize, mediaFit } from './fit';

test('returns max size when everything fits', () => {
  expect(fitFontSize(100, () => true)).toBe(100);
});

test('finds the largest size that fits', () => {
  // cabe hasta 63px inclusive
  expect(fitFontSize(100, (px) => px <= 63)).toBe(63);
});

test('never goes below the minimum', () => {
  expect(fitFontSize(100, () => false, 12)).toBe(12);
});

test('respects a custom minimum', () => {
  expect(fitFontSize(40, (px) => px <= 20, 16)).toBe(20);
});

test('lo vertical se muestra entero y lo horizontal llena la pantalla', () => {
  expect(mediaFit(1080, 1920)).toBe('contain'); // video tipo TikTok
  expect(mediaFit(1920, 1080)).toBe('cover');
  expect(mediaFit(1080, 1080)).toBe('cover'); // cuadrado: como siempre
  expect(mediaFit(0, 0)).toBe('cover'); // sin datos todavía
});
