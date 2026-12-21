import { expect, test } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const base = 'http://127.0.0.1:7788';

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/projection/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
}

const defaultDisplay = { position: 'middle', blackBox: true, fontFamily: 'Outfit', sizeVh: 10 };

test.beforeEach(async () => {
  await api('display', defaultDisplay);
  await api('black', { on: false });
  await api('clear', { on: false });
  await api('outputs', { on: true });
  await api('live', {
    title: 'Sublime gracia',
    kind: 'song',
    slides: [{ text: 'Sublime gracia del Señor\nque a un infeliz salvó' }, { text: 'Fui ciego mas hoy veo yo' }],
  });
});

test('la salida pública muestra el slide en vivo', async ({ page }) => {
  await page.goto('/output/public');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  await page.screenshot({ path: 'test-results/public-normal.png' });
});

test('pantalla negra tapa la salida pública', async ({ page }) => {
  await page.goto('/output/public');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  await api('black', { on: true });
  await expect(page.locator('[data-black]')).toBeVisible();
  await page.screenshot({ path: 'test-results/public-black.png' });
});

test('limpiar oculta la letra', async ({ page }) => {
  await page.goto('/output/public');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  await api('clear', { on: true });
  await expect(page.getByText('Sublime gracia del Señor')).toBeHidden();
});

test('posición arriba y abajo mueven la letra', async ({ page }) => {
  await page.goto('/output/public');
  const text = page.getByText('Sublime gracia del Señor');
  await api('display', { ...defaultDisplay, position: 'top' });
  await expect
    .poll(async () => (await text.boundingBox())!.y, { timeout: 5000 })
    .toBeLessThan(1080 / 3);
  await api('display', { ...defaultDisplay, position: 'bottom' });
  await expect
    .poll(async () => (await text.boundingBox())!.y, { timeout: 5000 })
    .toBeGreaterThan(1080 / 2);
  await page.screenshot({ path: 'test-results/public-bottom.png' });
});

test('caja negra se puede apagar', async ({ page }) => {
  await page.goto('/output/public');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  const box = page.locator('[data-slide-content]'); // la caja envuelve la letra (y la cita)
  await expect(box).toHaveCSS('background-color', 'rgb(0, 0, 0)');
  await api('display', { ...defaultDisplay, blackBox: false });
  await expect(box).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)');
  await page.screenshot({ path: 'test-results/public-sin-caja.png' });
});

test('la cita bíblica muestra referencia y versión más chicas', async ({ page }) => {
  await api('live', {
    title: 'Juan 3',
    kind: 'bible',
    slides: [{ text: 'Porque de tal manera amó Dios al mundo', reference: 'Juan 3:16 · RVR1960' }],
  });
  await page.goto('/output/public');
  await expect(page.getByText('Porque de tal manera')).toBeVisible();
  await expect(page.getByText('Juan 3:16 · RVR1960')).toBeVisible();
  await page.screenshot({ path: 'test-results/public-biblia.png' });
});

test('el escenario muestra actual, siguiente y reloj', async ({ page }) => {
  await page.goto('/output/stage');
  await expect(page.locator('[data-current]')).toContainText('Sublime gracia del Señor');
  await expect(page.locator('[data-next]')).toContainText('Fui ciego');
  await expect(page.locator('[data-clock]')).toHaveText(/^\d{2}:\d{2}$/);
  await page.screenshot({ path: 'test-results/stage.png' });
});

test('apagar la salida corta público y escenario', async ({ page }) => {
  await page.goto('/output/public');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();

  await api('outputs', { on: false });
  await expect(page.getByText('Sublime gracia del Señor')).toBeHidden();

  await page.goto('/output/stage');
  await expect(page.locator('[data-clock]')).toHaveCount(0);

  await api('outputs', { on: true });
  await expect(page.locator('[data-clock]')).toBeVisible();
});

test('el escenario ignora pantalla negra', async ({ page }) => {
  await page.goto('/output/stage');
  await api('black', { on: true });
  await expect(page.locator('[data-current]')).toContainText('Sublime gracia del Señor');
});

// Salida para OBS (fuente «Navegador»): la misma que la pública, al mismo tiempo que el proyector.
test('salida OBS sin fondo: transparente, solo la letra; pantalla negra no deja un rectángulo negro', async ({ page }) => {
  await page.goto('/output/obs?fondo=no');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  expect(await page.evaluate(() => getComputedStyle(document.documentElement).backgroundColor)).toBe('rgba(0, 0, 0, 0)');
  expect(await page.evaluate(() => getComputedStyle(document.body).backgroundColor)).toBe('rgba(0, 0, 0, 0)');
  expect(await page.locator('[data-page="obs"]').evaluate((el) => getComputedStyle(el).backgroundColor)).toBe('rgba(0, 0, 0, 0)');
  await page.screenshot({ path: 'test-results/obs-sin-fondo.png', omitBackground: true });
  await api('black', { on: true });
  await expect(page.getByText('Sublime gracia del Señor')).toBeHidden();
  await expect(page.locator('[data-black]')).toHaveCount(0);
});

// Pedido del dueño: OBS «sin fondo» solo lleva la letra; el PowerPoint (imágenes o HTML) no se superpone.
test('salida OBS sin fondo no muestra el PowerPoint; con fondo sí', async ({ page }) => {
  const fixture = resolve('test-results/e2e-deck.pptx');
  mkdirSync('test-results', { recursive: true });
  if (!existsSync(fixture)) {
    execFileSync('powershell', ['-ExecutionPolicy', 'Bypass', '-File', resolve('e2e/make-pptx.ps1'), '-Path', fixture, '-Slides', '3'], { timeout: 120_000 });
  }
  const form = new FormData();
  form.append('files', new File([readFileSync(fixture)], 'Anuncios E2E.pptx'));
  const upload = await fetch(`${base}/api/pptx/upload`, { method: 'POST', body: form });
  if (!upload.ok) throw new Error(`upload pptx: ${upload.status}`);
  const stored = (await (await fetch(`${base}/api/pptx`)).json()) as { hash: string; title: string }[];
  await api('pptx', { hash: stored[0].hash, title: stored[0].title, index: 0 });

  await page.goto('/output/obs');
  await expect(page.locator('[data-pptx-still]')).toBeVisible();
  await page.goto('/output/obs?fondo=no');
  await expect(page.locator('[data-page="obs"]')).toBeVisible();
  await expect(page.locator('[data-pptx-still]')).toHaveCount(0);
  await expect(page.locator('iframe')).toHaveCount(0);
});

test('salida OBS con fondo: igual que la pública', async ({ page }) => {
  await page.goto('/output/obs');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  expect(await page.locator('[data-page="obs"]').evaluate((el) => getComputedStyle(el).backgroundColor)).toBe('rgb(0, 0, 0)');
  await api('black', { on: true });
  await expect(page.locator('[data-black]')).toBeVisible();
});

test('salida OBS desde otra compu: el código va en la dirección y entra sola', async ({ page }) => {
  // simula ser otra compu de la red: el servidor todavía no la deja pasar
  let allowed = false;
  let sent = '';
  await page.route('**/api/system/info', (route) => (allowed ? route.continue() : route.fulfill({ status: 401 })));
  await page.route('**/api/auth', async (route) => {
    sent = (route.request().postDataJSON() as { code: string }).code;
    allowed = true;
    await route.fulfill({ status: 200 });
  });
  await page.goto('/output/obs?fondo=no&codigo=renuevo');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  expect(sent).toBe('renuevo');
  await expect(page.locator('[data-access-form]')).toHaveCount(0);
});

test('la salida OBS se recarga sola cuando la app se actualiza', async ({ page }) => {
  let version = '0.1.0';
  await page.route('**/api/system/info', (route) => route.fulfill({ json: { version } }));
  await page.clock.install();
  await page.goto('/output/obs');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  await page.evaluate(() => ((window as unknown as { marker: number }).marker = 1));
  version = '0.1.1';
  await page.clock.runFor(16_000);
  await expect.poll(() => page.evaluate(() => (window as unknown as { marker?: number }).marker)).toBeUndefined();
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
});

test('latencia operador → salida OBS', async ({ page }) => {
  await page.goto('/output/obs?fondo=no');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  const start = Date.now();
  await api('next');
  await expect(page.getByText('Fui ciego mas hoy veo yo')).toBeVisible();
  const elapsed = Date.now() - start;
  console.log(`latencia API→OBS: ${elapsed} ms`);
  expect(elapsed).toBeLessThan(250);
});

test('latencia operador → salida', async ({ page }) => {
  await page.goto('/output/public');
  await expect(page.getByText('Sublime gracia del Señor')).toBeVisible();
  const start = Date.now();
  await api('next');
  await expect(page.getByText('Fui ciego mas hoy veo yo')).toBeVisible();
  const elapsed = Date.now() - start;
  console.log(`latencia API→render: ${elapsed} ms`);
  expect(elapsed).toBeLessThan(250);
});

test('la miniatura de escenario del operador ajusta textos largos sin cortarlos', async ({ page }) => {
  const long = 'En estos valles, en Tilcara y en Humahuaca, se hablaba la lengua omaguaca. Hoy nadie la habla. '.repeat(3);
  await api('live', { title: 'Largo', kind: 'song', slides: [{ text: long }, { text: long + long }] });
  await page.goto('/');
  for (const sel of ['[data-stage-mini-current]', '[data-stage-mini-next]']) {
    const box = page.locator(sel);
    await expect(box).toBeVisible();
    await expect
      .poll(() => box.evaluate((el) => {
        const text = el.querySelector('span')!.getBoundingClientRect();
        const area = el.getBoundingClientRect();
        // varias líneas y nada fuera del área visible
        return text.height > 20 && text.bottom <= area.bottom + 1 && text.right <= area.right + 1;
      }), { timeout: 5000 })
      .toBe(true);
  }
  await page.locator('[data-stage-mini-current]').screenshot({ path: 'test-results/stage-mini-largo.png' });
});

// Ester 8:9, el versículo más largo de la Biblia: el peor caso para el ajuste de letra.
const longVerse =
  'Entonces fueron llamados los escribanos del rey en el mes tercero, que es Siván, a los veintitrés días de ese mes; y se escribió conforme a todo lo que mandó Mardoqueo, a los judíos, y a los sátrapas, los capitanes y los príncipes de las provincias que había desde la India hasta Etiopía, ciento veintisiete provincias; a cada provincia según su escritura, y a cada pueblo conforme a su lengua, a los judíos también conforme a su escritura y lengua.';

// el texto completo (con su cita) tiene que quedar dentro del margen de la pantalla
async function expectInsideMargins(
  page: import('@playwright/test').Page,
  label: string,
  ...mustShow: string[] // por defecto, el final de Ester 8:9 y su cita
) {
  await expect
    .poll(async () => {
      const { width, height } = page.viewportSize()!;
      const margin = width * 0.03;
      const box = (await page.locator('[data-slide-content]').boundingBox())!;
      return (
        box.y >= margin - 1 && box.y + box.height <= height - margin + 1 && box.x >= margin - 1 && box.x + box.width <= width - margin + 1
      );
    }, { message: `${label}: el versículo se sale de la pantalla` })
    .toBe(true);
  for (const text of mustShow.length ? mustShow : ['conforme a su escritura y lengua.', 'Ester 8:9']) {
    await expect(page.locator('[data-slide-content]')).toContainText(text);
  }
}

test('un versículo larguísimo entra completo en cualquier resolución y posición', async ({ page }) => {
  for (const position of ['top', 'middle', 'bottom']) {
    await api('display', { ...defaultDisplay, position, verseSizeVh: 16, referenceSizeVh: 8 });
    await api('live', { title: 'Ester 8', kind: 'bible', slides: [{ text: longVerse, reference: 'Ester 8:9 · RVR1960' }] });
    for (const [width, height] of [[1920, 1080], [1366, 768], [1024, 768], [800, 600]]) {
      await page.setViewportSize({ width, height });
      await page.goto('/output/public');
      await expectInsideMargins(page, `${position} ${width}x${height}`);
    }
  }
  await page.screenshot({ path: 'test-results/public-long-verse.png' });
});

// Regresión de 0.1.24: en resoluciones donde el margen no da un número entero de píxeles
// (1920x1080, 1024x768…) un texto de varias líneas nunca "entraba" por un redondeo de
// menos de 1 px, y la letra se achicaba hasta quedar en UNA línea diminuta.
const lineCount = (page: import('@playwright/test').Page) =>
  page.locator('[data-slide-text]').evaluate((el) => {
    const range = document.createRange();
    range.selectNodeContents(el);
    return new Set([...range.getClientRects()].map((r) => Math.round(r.top))).size;
  });
const fontPx = async (page: import('@playwright/test').Page) =>
  parseFloat(await page.locator('[data-slide-content]').evaluate((el) => getComputedStyle(el).fontSize));

test('un texto de varias líneas usa la letra más grande que entra, en vez de achicarse a una línea', async ({ page }) => {
  const john =
    'Porque de tal manera amó Dios al mundo, que ha dado a su Hijo unigénito, para que todo aquel que en él cree, no se pierda, mas tenga vida eterna.';
  for (const [width, height] of [[1920, 1080], [1366, 768], [1280, 720], [1024, 768], [800, 600]]) {
    await page.setViewportSize({ width, height });
    await api('display', defaultDisplay);

    await api('live', { title: 'Juan 3', kind: 'bible', slides: [{ text: john, reference: 'Juan 3:16 · RVR1960' }] });
    await page.goto('/output/public');
    await expectInsideMargins(page, `Juan 3:16 ${width}x${height}`, 'vida eterna.', 'Juan 3:16');
    await expect.poll(() => lineCount(page), { message: `Juan 3:16 ${width}x${height}: líneas` }).toBeGreaterThanOrEqual(3);
    expect(await fontPx(page), `Juan 3:16 ${width}x${height}: tamaño`).toBeGreaterThanOrEqual(height * 0.08);

    // hasta el versículo más largo de la Biblia queda legible desde el fondo del salón
    await api('live', { title: 'Ester 8', kind: 'bible', slides: [{ text: longVerse, reference: 'Ester 8:9 · RVR1960' }] });
    await expect(page.locator('[data-slide-text]')).toContainText('Mardoqueo');
    await expect.poll(() => fontPx(page), { message: `Ester 8:9 ${width}x${height}: tamaño` }).toBeGreaterThanOrEqual(height * 0.05);

    // y una estrofa de canción con renglones largos
    await api('live', { title: 'Canción', kind: 'song', slides: [{ text: 'Cuán grande es Él, cuán grande es Él, mi corazón entona la canción\nCuán grande es Él' }] });
    await expect(page.locator('[data-slide-text]')).toContainText('entona');
    await expect.poll(() => fontPx(page), { message: `canción ${width}x${height}: tamaño` }).toBeGreaterThanOrEqual(height * 0.09);
  }
});

// Regresión de 0.1.25: al pasar de diapositiva el ajuste medía el texto ANTERIOR (todavía en
// pantalla) y dejaba la letra con el tamaño de la diapositiva de antes.
test('al pasar de diapositiva, cada una queda con su propio tamaño de letra', async ({ page }) => {
  const long = 'Cuán grande es Él, cuán grande es Él, mi corazón entona la canción, cuán grande es Él, cuán grande es Él\n'.repeat(4).trim();
  await api('live', { title: 'Mezcla', kind: 'song', slides: [{ text: long }, { text: 'Amén' }, { text: long }] });
  await page.setViewportSize({ width: 1920, height: 1080 });
  await page.goto('/output/public');
  await expect(page.locator('[data-slide-text]')).toContainText('entona');
  const longSize = await fontPx(page);
  expect(longSize).toBeLessThan(100); // la estrofa larga necesita achicarse

  await api('next');
  await expect(page.locator('[data-slide-text]')).toHaveText('Amén');
  await expect.poll(() => fontPx(page)).toBe(108); // la corta vuelve al tamaño de Ajustes (10 % de 1080)

  await api('next');
  await expect(page.locator('[data-slide-text]')).toContainText('entona');
  await expect.poll(() => fontPx(page)).toBe(longSize); // y la larga vuelve a achicarse
  await expectInsideMargins(page, 'estrofa larga tras una corta', 'entona');
  const box = (await page.locator('[data-slide-content]').boundingBox())!;
  expect(box.y).toBeGreaterThanOrEqual(0);
  expect(box.y + box.height).toBeLessThanOrEqual(1080);

  // de un versículo largo a una canción (cambia el tipo de contenido)
  await api('live', { title: 'Ester 8', kind: 'bible', slides: [{ text: longVerse, reference: 'Ester 8:9 · RVR1960' }] });
  await expect(page.locator('[data-slide-text]')).toContainText('Mardoqueo');
  await api('live', { title: 'Corta', kind: 'song', slides: [{ text: 'Amén' }] });
  await expect(page.locator('[data-slide-text]')).toHaveText('Amén');
  await expect.poll(() => fontPx(page)).toBe(108);
});

test('si cambia la resolución con el versículo en pantalla, la letra se vuelve a ajustar sola', async ({ page }) => {
  await api('display', { ...defaultDisplay, position: 'bottom' });
  await api('live', { title: 'Ester 8', kind: 'bible', slides: [{ text: longVerse, reference: 'Ester 8:9 · RVR1960' }] });
  await page.setViewportSize({ width: 1920, height: 1080 });
  await page.goto('/output/public');
  await expectInsideMargins(page, '1920x1080');

  await page.setViewportSize({ width: 1024, height: 600 }); // sin recargar
  await expectInsideMargins(page, '1024x600');
});

test('un versículo corto conserva el tamaño elegido en Ajustes', async ({ page }) => {
  await api('display', { ...defaultDisplay, verseSizeVh: 10 });
  await api('live', { title: 'Juan 11', kind: 'bible', slides: [{ text: 'Jesús lloró.', reference: 'Juan 11:35 · RVR1960' }] });
  await page.setViewportSize({ width: 1920, height: 1080 });
  await page.goto('/output/public');
  await expect(page.locator('[data-slide-content]')).toHaveCSS('font-size', '108px'); // 10 % de 1080: no se achica de más
});
