import { expect, test } from 'vitest';
import { handleEscape, pushEscape } from './escape';

const esc = { key: 'Escape' };

test('solo responde la ventana de arriba y al cerrarla responde la de abajo', () => {
  const calls: string[] = [];
  const removeSettings = pushEscape(() => calls.push('ajustes'));
  const removeShortcuts = pushEscape(() => calls.push('atajos'));
  expect(handleEscape(esc)).toBe(true);
  expect(calls).toEqual(['atajos']);
  removeShortcuts();
  expect(handleEscape(esc)).toBe(true);
  expect(calls).toEqual(['atajos', 'ajustes']);
  removeSettings();
  expect(handleEscape(esc)).toBe(false);
});

test('ignora otras teclas, Esc ya usado, composición y repetición', () => {
  const calls: string[] = [];
  const remove = pushEscape(() => calls.push('x'));
  expect(handleEscape({ key: 'Enter' })).toBe(false);
  expect(handleEscape({ key: 'Escape', defaultPrevented: true })).toBe(false);
  expect(handleEscape({ key: 'Escape', isComposing: true })).toBe(false);
  expect(handleEscape({ key: 'Escape', repeat: true })).toBe(false);
  expect(calls).toEqual([]);
  remove();
});

test('quitar una ventana que no está arriba no toca a las demás', () => {
  const calls: string[] = [];
  const removeA = pushEscape(() => calls.push('a'));
  const removeB = pushEscape(() => calls.push('b'));
  removeA();
  handleEscape(esc);
  expect(calls).toEqual(['b']);
  removeB();
});
