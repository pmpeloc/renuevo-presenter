import { expect, test } from 'vitest';
import { noteStyle, uploadDeck } from './deck';

// Elegir el .zip en el selector: Windows lo abre como carpeta pero los archivos no se pueden leer.
test('un archivo ilegible devuelve un error en vez de fallar en silencio', async () => {
  const unreadable = new File(['x'], 'diapositivas.html');
  unreadable.text = () => Promise.reject(new DOMException('no se puede leer', 'NotReadableError'));
  expect(await uploadDeck([unreadable])).toEqual({ error: expect.stringMatching(/descomprim/i) });
});

// Cajas de color en los apuntes (como el bosquejo HTML): solo estilos en línea con valores literales seguros.
test('una caja conserva fondo, borde izquierdo, padding, esquinas y márgenes', () => {
  expect(noteStyle('background-color: #3a1414; border-left: 4px solid #e05555; padding: .6em .9em; border-radius: 8px; margin-top: 12px; margin-bottom: .5em', true)).toBe(
    'background-color: #3a1414; border-left: 4px solid #e05555; padding: .6em .9em; border-radius: 8px; margin-top: 12px; margin-bottom: .5em',
  );
});

test('el shorthand background con solo un color pasa a background-color', () => {
  expect(noteStyle('background: #1d2b16', true)).toBe('background-color: #1d2b16');
  expect(noteStyle('background: rgba(245, 213, 71, 0.12)', true)).toBe('background-color: rgba(245, 213, 71, 0.12)');
});

test('el texto en línea conserva color, fondo, negrita, cursiva y subrayado', () => {
  expect(noteStyle('color: #FF8A47; background-color: yellow; font-weight: 700; font-style: italic; text-decoration: underline', false)).toBe(
    'color: #FF8A47; background-color: yellow; font-weight: 800; font-style: italic; text-decoration: underline',
  );
});

test('los estilos de caja no se aplican a elementos en línea', () => {
  expect(noteStyle('padding: 4px; border-left: 3px solid red; border-radius: 4px; margin-top: 4px; color: red', false)).toBe('color: red');
});

test('el subrayado en bloques no hace falta y se descarta', () => {
  expect(noteStyle('text-decoration: underline', true)).toBe('');
});

test('se descartan valores peligrosos o fuera de rango', () => {
  for (const css of [
    'background: url(https://x.com/a.png)',
    'background: #000 url(x.png)',
    'background-color: var(--rojo)',
    'color: expression(alert(1))',
    'border-left: 40px solid red',
    'border-left: 4px dashed red',
    'border-left: 4px solid url(x)',
    'padding: 200px',
    'padding: 3em',
    'padding: 10%',
    'padding: calc(10px + 1em)',
    'border-radius: 50px',
    'margin-top: 100px',
    'margin-bottom: 5em',
    'margin-top: -10px',
    'position: fixed',
    'display: none',
    'font-size: 90px',
    'width: 100%',
    'text-decoration: line-through',
    'font-style: oblique',
  ]) expect(noteStyle(css, true), css).toBe('');
});

test('un estilo roto no se lleva puestos a los válidos', () => {
  expect(noteStyle('position: fixed;; color: red; background-color: var(--x); padding: 8px', true)).toBe('color: red; padding: 8px');
});
