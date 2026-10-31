import { expect, test } from '@playwright/test';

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
  const box = page.getByText('Sublime gracia del Señor');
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
