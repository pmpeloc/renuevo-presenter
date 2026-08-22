import { expect, test } from 'vitest';
import { formatClock } from './clock';

test('formats hours and minutes with leading zeros', () => {
  expect(formatClock(new Date(2026, 0, 1, 9, 5))).toBe('09:05');
  expect(formatClock(new Date(2026, 0, 1, 19, 42))).toBe('19:42');
});
