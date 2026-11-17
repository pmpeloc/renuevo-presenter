import { expect, test } from 'vitest';
import { actionFor, assignShortcut, comboOf, parseShortcuts, DEFAULT_SHORTCUTS } from './shortcuts';

const key = (k: string, mods: Partial<{ ctrlKey: boolean; altKey: boolean; shiftKey: boolean }> = {}) => ({
  key: k,
  ctrlKey: false,
  altKey: false,
  shiftKey: false,
  ...mods,
});

test('una letra vale igual en minúscula o mayúscula', () => {
  expect(comboOf(key('l'))).toBe('L');
  expect(comboOf(key('L', { shiftKey: true }))).toBe('L');
});

test('teclas de función y combinaciones', () => {
  expect(comboOf(key('F2'))).toBe('F2');
  expect(comboOf(key('b', { ctrlKey: true }))).toBe('Ctrl+B');
  expect(comboOf(key('F5', { altKey: true, shiftKey: true }))).toBe('Alt+Shift+F5');
});

test('flechas, espacio y teclas de sistema no se pueden asignar', () => {
  for (const k of ['ArrowRight', 'ArrowLeft', 'ArrowUp', 'ArrowDown', ' ', 'Tab', 'Enter', 'Escape', 'Control', 'Shift', 'Alt', 'Meta']) {
    expect(comboOf(key(k))).toBeNull();
  }
});

test('por defecto 1 = letras, 2 = diapositivas, 3 = Biblia', () => {
  expect(actionFor(DEFAULT_SHORTCUTS, '1')).toBe('tabSongs');
  expect(actionFor(DEFAULT_SHORTCUTS, '2')).toBe('tabPptx');
  expect(actionFor(DEFAULT_SHORTCUTS, '3')).toBe('tabBible');
  expect(actionFor(DEFAULT_SHORTCUTS, 'F2')).toBeNull();
});

test('asignar una tecla ya usada se la saca a la otra acción', () => {
  const map = assignShortcut(DEFAULT_SHORTCUTS, 'clear', '1');
  expect(actionFor(map, '1')).toBe('clear');
  expect(map.tabSongs).toBeUndefined();
});

test('quitar una tecla deja la acción sin atajo', () => {
  const map = assignShortcut(DEFAULT_SHORTCUTS, 'tabSongs', null);
  expect(actionFor(map, '1')).toBeNull();
});

test('lo guardado corrupto o con acciones desconocidas vuelve a los valores por defecto o se filtra', () => {
  expect(parseShortcuts('no es json')).toEqual(DEFAULT_SHORTCUTS);
  expect(parseShortcuts(null)).toEqual(DEFAULT_SHORTCUTS);
  expect(parseShortcuts('[1,2]')).toEqual(DEFAULT_SHORTCUTS);
  expect(parseShortcuts('{"clear":"F2","inventada":"X","black":7}')).toEqual({ clear: 'F2' });
});
