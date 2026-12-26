import { expect, test } from 'vitest';
import { frameDelta, stallOf } from './telemetry';

test('un latido que llega tarde es un freno; a tiempo, oculto o tras suspender la compu, no', () => {
  expect(stallOf(500, false)).toBe(0);
  expect(stallOf(800, false)).toBe(0); // 300 ms de atraso: no se siente
  expect(stallOf(2500, false)).toBe(2000);
  expect(stallOf(2500, true)).toBe(0); // ventana minimizada: el navegador frena los relojes a propósito
  expect(stallOf(3_600_000, false)).toBe(0);
});

test('los cuadros se cuentan desde la última vez, y un video nuevo empieza de cero', () => {
  expect(frameDelta({ dropped: 3, total: 100 }, { dropped: 5, total: 400 })).toEqual({ dropped: 2, frames: 300 });
  expect(frameDelta({ dropped: 5, total: 400 }, { dropped: 1, total: 50 })).toEqual({ dropped: 1, frames: 50 });
});
