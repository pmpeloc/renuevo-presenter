import { expect, test } from 'vitest';
import { matchIndex } from './slides';

test('si el slide actual sigue existiendo, va a su nueva posición', () => {
  expect(matchIndex(['a', 'b', 'c'], 1, ['x', 'a', 'b', 'c'])).toBe(2);
});

test('si el slide actual fue eliminado, cae al anterior que sobreviva', () => {
  expect(matchIndex(['a', 'b', 'c'], 1, ['a', 'c'])).toBe(0);
});

test('si nada sobrevive, arranca del principio', () => {
  expect(matchIndex(['a', 'b'], 1, ['x', 'y'])).toBe(0);
});
