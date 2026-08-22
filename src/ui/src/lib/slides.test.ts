import { expect, test } from 'vitest';
import { splitSlides } from './slides';

test('una línea en blanco separa slides', () => {
  expect(splitSlides('uno\ndos\n\ntres')).toEqual(['uno\ndos', 'tres']);
});

test('varias líneas en blanco seguidas cuentan como una sola separación', () => {
  expect(splitSlides('uno\n\n\n\ndos')).toEqual(['uno', 'dos']);
});

test('normaliza CRLF y recorta espacios al borde de cada slide', () => {
  expect(splitSlides('uno\r\n\r\n  dos  \r\ntres  ')).toEqual(['uno', 'dos\ntres']);
});

test('texto vacío o solo espacios produce cero slides', () => {
  expect(splitSlides('')).toEqual([]);
  expect(splitSlides('  \n \n')).toEqual([]);
});

test('una línea con solo espacios también separa', () => {
  expect(splitSlides('uno\n   \ndos')).toEqual(['uno', 'dos']);
});
