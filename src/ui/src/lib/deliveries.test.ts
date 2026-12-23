import { afterEach, expect, test, vi } from 'vitest';
import { fetchDeliveries, importPending } from './deliveries';

afterEach(() => vi.unstubAllGlobals());

const json = (body: unknown) => new Response(JSON.stringify(body), { headers: { 'content-type': 'application/json' } });

test('sin el servicio de entregas (contesta la página) no hay nada que hacer', async () => {
  vi.stubGlobal('fetch', async () => new Response('<html></html>', { headers: { 'content-type': 'text/html' } }));
  expect(await fetchDeliveries()).toBeNull();
});

test('un .zip sin diapositivas se informa al host', async () => {
  const calls: [string, unknown][] = [];
  vi.stubGlobal('fetch', async (url: string, init?: RequestInit) => {
    calls.push([url, init?.body]);
    return url.endsWith('/failed') ? json({}) : new Response('nada');
  });
  await importPending([{ id: 'a', version: 2, title: 'X', files: ['mi carpeta/ñ.txt'] }]);
  expect(calls[0]![0]).toBe('/api/deliveries/a/2/files/mi%20carpeta/%C3%B1.txt');
  expect(calls[1]).toEqual(['/api/deliveries/a/2/failed', JSON.stringify({ message: 'El .zip no trae diapositivas.' })]);
});

test('si se corta la lectura no se informa un error: queda pendiente', async () => {
  const urls: string[] = [];
  vi.stubGlobal('fetch', async (url: string) => {
    urls.push(url);
    return new Response('', { status: 500 });
  });
  await importPending([{ id: 'b', version: 1, title: 'X', files: ['a.html'] }]);
  expect(urls).toHaveLength(1);
});

test('dos avisos seguidos no importan dos veces la misma', async () => {
  let reads = 0;
  vi.stubGlobal('fetch', async (url: string) => {
    if (url.includes('/files/')) reads++;
    return json({});
  });
  const deck = { id: 'c', version: 1, title: 'X', files: ['a.txt'] };
  await Promise.all([importPending([deck]), importPending([deck])]);
  expect(reads).toBe(1);
});
