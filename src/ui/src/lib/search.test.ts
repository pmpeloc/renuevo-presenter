import { expect, test } from 'vitest';
import { searchByName } from './search';

const all = ['Fuego_azul-loop.mp4', 'Jóvenes: Buscadme · 26/12', 'Cielo de noche', 'Noche', 'Noche de fuego'];
const find = (query: string) => searchByName(all, query, (name) => name);

test('sin texto quedan todos, en el mismo orden', () => {
  expect(find('')).toEqual(all);
  expect(find('   ')).toEqual(all);
});

test('encuentra una parte del nombre sin importar tildes ni mayúsculas', () => {
  expect(find('JOVENES')).toEqual(['Jóvenes: Buscadme · 26/12']);
  expect(find('busc')).toEqual(['Jóvenes: Buscadme · 26/12']);
});

test('las palabras van en cualquier orden y los signos del nombre de archivo no molestan', () => {
  expect(find('azul fuego')).toEqual(['Fuego_azul-loop.mp4']);
  expect(find('26/12')).toEqual(['Jóvenes: Buscadme · 26/12']);
});

test('primero el nombre exacto, después los que empiezan así', () => {
  expect(find('noche')).toEqual(['Noche', 'Noche de fuego', 'Cielo de noche']);
});

test('el nombre exacto vale con o sin la terminación del archivo', () => {
  expect(searchByName(['fuego lento.mp4', 'fuego.mp4'], 'fuego', (n) => n)[0]).toBe('fuego.mp4');
});

test('sin coincidencias no queda ninguno', () => {
  expect(find('navidad')).toEqual([]);
  expect(find('···')).toEqual([]);
});
