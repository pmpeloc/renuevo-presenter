import { expect, test } from 'vitest';
import { matchIndex } from './slides';

test('si el slide actual sigue existiendo, va a su nueva posición', () => {
  expect(matchIndex(['a', 'b', 'c'], 1, ['x', 'a', 'b', 'c'])).toBe(2);
});

test('si el slide actual fue eliminado, cae al anterior que sobreviva', () => {
  expect(matchIndex(['a', 'b', 'c'], 1, ['a', 'c'])).toBe(0);
});

test('si nada sobrevive y cambió la cantidad, arranca del principio', () => {
  expect(matchIndex(['a', 'b'], 1, ['x', 'y', 'z'])).toBe(0);
});

// edición en vivo: lo más común es corregir justo la diapositiva que está en pantalla
test('si se corrigió el slide actual sin agregar ni quitar slides, se queda en el mismo lugar', () => {
  expect(matchIndex(['a', 'b', 'c'], 1, ['a', 'b corregida', 'c'])).toBe(1);
  expect(matchIndex(['a', 'b', 'c'], 0, ['A', 'b', 'c'])).toBe(0);
});

test('si se le dio formato a toda la canción (cambian todos los slides), se queda en el mismo lugar', () => {
  expect(matchIndex(['a', 'b', 'c'], 2, ['[b]a[/b]', '[b]b[/b]', '[b]c[/b]'])).toBe(2);
});
