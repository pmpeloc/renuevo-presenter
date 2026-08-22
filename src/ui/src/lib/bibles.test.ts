import { expect, test } from 'vitest';
import { preferredVersion } from './bibles';

test('prefiere RVR1960 exacta', () => {
  expect(preferredVersion([{ code: 'NVI' }, { code: 'RVR1960' }])?.code).toBe('RVR1960');
});

test('acepta variantes con 1960', () => {
  expect(preferredVersion([{ code: 'NVI' }, { code: 'RV1960' }])?.code).toBe('RV1960');
});

test('sin 1960 usa la primera', () => {
  expect(preferredVersion([{ code: 'NVI' }, { code: 'LBLA' }])?.code).toBe('NVI');
});

test('lista vacía devuelve undefined', () => {
  expect(preferredVersion([])).toBeUndefined();
});
