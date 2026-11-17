import { expect, test } from 'vitest';
import { applyTag, clearFormat, parseRich, stripRich } from './richText';

test('texto sin marcas queda en un solo tramo', () => {
  expect(parseRich('Santo, Santo\nes el Señor')).toEqual([{ text: 'Santo, Santo\nes el Señor' }]);
});

test('negrita, cursiva y subrayado sobre una parte', () => {
  expect(parseRich('Santo [b]Santo[/b] [i]es[/i] [u]el Señor[/u]')).toEqual([
    { text: 'Santo ' },
    { text: 'Santo', b: true },
    { text: ' ' },
    { text: 'es', i: true },
    { text: ' ' },
    { text: 'el Señor', u: true },
  ]);
});

test('color y tamaño, anidados con otros formatos', () => {
  expect(parseRich('[color=#FFD400][u]Rey[/u] de reyes[/color] [size=150]¡Aleluya![/size]')).toEqual([
    { text: 'Rey', u: true, color: '#FFD400' },
    { text: ' de reyes', color: '#FFD400' },
    { text: ' ' },
    { text: '¡Aleluya!', size: 150 },
  ]);
});

test('una marca sin cerrar vale hasta el final y un cierre suelto no se muestra', () => {
  expect(parseRich('[b]Santo')).toEqual([{ text: 'Santo', b: true }]);
  expect(parseRich('Santo[/b] es')).toEqual([{ text: 'Santo es' }]);
});

test('lo que no es una marca válida queda como texto (acordes, colores inventados)', () => {
  for (const literal of ['[B] Santo', '[Am] Santo', '[color=rojo]Santo', '[size=9999]Santo', '[b=1]Santo']) {
    expect(parseRich(literal)).toEqual([{ text: literal }]);
  }
});

test('stripRich deja solo el texto', () => {
  expect(stripRich('[color=#FFD400][b]Rey[/b] de reyes[/color]\n[size=150]Aleluya[/size] [B]')).toBe('Rey de reyes\nAleluya [B]');
});

// --- botones del editor ---

test('aplicar negrita envuelve lo seleccionado y lo deja seleccionado', () => {
  const result = applyTag('Santo es el Señor', 0, 5, 'b');
  expect(result.value).toBe('[b]Santo[/b] es el Señor');
  expect(result.value.slice(result.start, result.end)).toBe('[b]Santo[/b]');
});

test('aplicar dos veces la misma marca la quita', () => {
  const once = applyTag('Santo es', 0, 5, 'b');
  const twice = applyTag(once.value, once.start, once.end, 'b');
  expect(twice.value).toBe('Santo es');
});

test('una selección de varias líneas o diapositivas se marca línea por línea', () => {
  const text = 'uno\ndos\n\ntres';
  expect(applyTag(text, 0, text.length, 'i').value).toBe('[i]uno[/i]\n[i]dos[/i]\n\n[i]tres[/i]');
});

test('sin nada seleccionado se aplica a la línea donde está el cursor', () => {
  expect(applyTag('uno\ndos\ntres', 5, 5, 'u').value).toBe('uno\n[u]dos[/u]\ntres');
});

test('cambiar el color de algo ya coloreado reemplaza el color, no lo anida', () => {
  const yellow = applyTag('Rey', 0, 3, 'color', '#FFD400');
  expect(yellow.value).toBe('[color=#FFD400]Rey[/color]');
  expect(applyTag(yellow.value, yellow.start, yellow.end, 'color', '#FF0000').value).toBe('[color=#FF0000]Rey[/color]');
});

test('quitar formato limpia la selección, o todo si no hay selección', () => {
  const text = '[b]uno[/b] [i]dos[/i]';
  expect(clearFormat(text, 0, 10).value).toBe('uno [i]dos[/i]');
  expect(clearFormat(text, 3, 3).value).toBe('uno dos');
});
