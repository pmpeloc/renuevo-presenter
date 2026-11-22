import { expect, test } from 'vitest';
import { fitFontSize, mediaFit, upcomingCount } from './fit';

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

test('próximas: tantas filas enteras de 16:9 como entren, sin pasarse de las que quedan', () => {
  // 2 columnas de 161px en 330px de ancho (gap 8): cada fila mide 90.6 + 8
  expect(upcomingCount({ width: 330, height: 300, columns: 2, gap: 8, left: 20 })).toBe(6);
  expect(upcomingCount({ width: 330, height: 300, columns: 2, gap: 8, left: 3 })).toBe(3);
  expect(upcomingCount({ width: 330, height: 60, columns: 2, gap: 8, left: 20 })).toBe(0);
  expect(upcomingCount({ width: 0, height: 300, columns: 2, gap: 8, left: 20 })).toBe(0);
});
