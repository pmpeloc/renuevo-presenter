import { describe, expect, it } from 'vitest';
import { formatVideoRate, loopRestartDue, nextVideoRate, videoDrift } from './loop';

describe('loopRestartDue', () => {
  it('vuelve a 0 a 1 s del final con loop prendido', () => {
    expect(loopRestartDue(8.99, 10, true)).toBe(false);
    expect(loopRestartDue(9, 10, true)).toBe(true);
    expect(loopRestartDue(9.8, 10, true)).toBe(true);
  });
  it('no hace nada sin loop', () => {
    expect(loopRestartDue(9.5, 10, false)).toBe(false);
  });
  it('videos de 2 s o menos quedan con el loop nativo', () => {
    expect(loopRestartDue(1.5, 2, true)).toBe(false);
    expect(loopRestartDue(2.5, 3, true)).toBe(true);
  });
  it('ignora duraciones no finitas (video sin cargar)', () => {
    expect(loopRestartDue(0, Number.NaN, true)).toBe(false);
    expect(loopRestartDue(0, Infinity, true)).toBe(false);
  });
});

describe('videoDrift', () => {
  it('es la diferencia simple sin loop', () => {
    expect(videoDrift(0.2, 9.3, 10, false)).toBeCloseTo(9.1);
  });
  it('en loop, cerca del empalme las posiciones están cerca', () => {
    expect(videoDrift(0.2, 9.3, 10, true)).toBeCloseTo(0.1);
    expect(videoDrift(3, 4, 10, true)).toBeCloseTo(1);
  });
});

describe('velocidad', () => {
  it('cicla 1 → 0,75 → 0,5 → 1', () => {
    expect(nextVideoRate(null)).toBe(0.75);
    expect(nextVideoRate(1)).toBe(0.75);
    expect(nextVideoRate(0.75)).toBe(0.5);
    expect(nextVideoRate(0.5)).toBe(1);
  });
  it('se muestra con coma decimal', () => {
    expect(formatVideoRate(undefined)).toBe('1×');
    expect(formatVideoRate(0.75)).toBe('0,75×');
    expect(formatVideoRate(0.5)).toBe('0,5×');
  });
});
