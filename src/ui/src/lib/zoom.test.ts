import { expect, test } from 'vitest';
import { fitZoom } from './zoom';

test('pantallas grandes quedan como están', () => {
  expect(fitZoom(1920, 1009)).toBe(1); // 1080p al 100 %
  expect(fitZoom(1536, 800)).toBe(1); // 1080p con Windows al 125 %
});

test('una netbook de 1366x768 se achica hasta que entra todo', () => {
  expect(fitZoom(1366, 700)).toBeCloseTo(0.875, 3); // manda el alto
  expect(fitZoom(1366, 760)).toBeCloseTo(0.889, 3); // manda el ancho
});

test('la misma netbook con Windows al 150 % llega al mismo resultado en pantalla', () => {
  // 1366x700 físicos al 150 % son 911x467 px de página: el zoom compensa la escala de Windows
  expect(fitZoom(911, 467) * 1.5).toBeCloseTo(fitZoom(1366, 700), 2);
});

test('nunca agranda ni baja de un mínimo legible', () => {
  expect(fitZoom(3840, 2160)).toBe(1);
  expect(fitZoom(300, 200)).toBe(0.4);
});
