import { expect, test } from 'vitest';
import { uploadDeck } from './deck';

// Elegir el .zip en el selector: Windows lo abre como carpeta pero los archivos no se pueden leer.
test('un archivo ilegible devuelve un error en vez de fallar en silencio', async () => {
  const unreadable = new File(['x'], 'diapositivas.html');
  unreadable.text = () => Promise.reject(new DOMException('no se puede leer', 'NotReadableError'));
  expect(await uploadDeck([unreadable])).toEqual({ error: expect.stringMatching(/descomprim/i) });
});
