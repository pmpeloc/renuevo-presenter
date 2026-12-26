import { expect, test } from 'vitest';
import { allTags, sortMedia, splitTags, toggleTag } from './mediaOrder';

const media = (originalName: string, createdAt: string, uses: number, tags = '') => ({ originalName, createdAt, uses, tags });
const items = [
  media('Árbol.mp4', '2026-01-02', 1, 'lento'),
  media('zorro 10.mp4', '2026-01-03', 5, 'rápido,Navidad'),
  media('zorro 2.mp4', '2026-01-01', 5, 'Lento'),
];
const names = (order: Parameters<typeof sortMedia>[1]) => sortMedia(items, order).map((m) => m.originalName);

test('ordena por fecha, por uso y por nombre sin tocar la lista original', () => {
  const before = [...items];
  expect(names('newest')).toEqual(['zorro 10.mp4', 'Árbol.mp4', 'zorro 2.mp4']);
  expect(names('oldest')).toEqual(['zorro 2.mp4', 'Árbol.mp4', 'zorro 10.mp4']);
  expect(names('used')).toEqual(['zorro 10.mp4', 'zorro 2.mp4', 'Árbol.mp4']); // empate: el más nuevo
  expect(names('name')).toEqual(['Árbol.mp4', 'zorro 2.mp4', 'zorro 10.mp4']); // tildes y números como se leen
  expect(items).toEqual(before);
});

test('las etiquetas se juntan sin repetir por mayúsculas', () => {
  expect(splitTags('')).toEqual([]);
  expect(allTags(items)).toEqual(['lento', 'Navidad', 'rápido']);
});

test('tocar una etiqueta la pone o la saca, y una escrita distinto usa la que ya existe', () => {
  expect(toggleTag(['lento'], 'Lento', [])).toEqual([]);
  expect(toggleTag([], ' RÁPIDO ', ['rápido'])).toEqual(['rápido']);
  expect(toggleTag(['lento'], '  ', [])).toEqual(['lento']);
});
