import { expect, test } from '@playwright/test';

// Bordeado, transiciones de la letra, posición (ahora en Ajustes) y borrar canciones de la lista.
const base = 'http://127.0.0.1:7788';

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

const defaultDisplay = { position: 'middle', blackBox: true, fontFamily: 'Outfit', sizeVh: 10 };

test.beforeEach(async () => {
  await api('projection/display', defaultDisplay);
  await api('projection/black', { on: false });
  await api('projection/clear', { on: false });
  await api('projection/outputs', { on: true });
  await api('projection/live', { title: 'Sublime gracia', kind: 'song', slides: [{ text: 'uno' }, { text: 'dos' }] });
});
test.afterEach(async () => {
  await api('projection/display', defaultDisplay); // los ajustes quedan guardados: no dejarlos para otros tests
});

test('Bordeado: reemplaza a "Caja negra", se prende, se apaga y se elige su color', async ({ page, browser }) => {
  const output = await browser.newPage();
  await output.goto('/output/public');
  const box = output.locator('[data-slide-content]');
  await expect(box).toHaveCSS('background-color', 'rgb(0, 0, 0)');

  await page.goto('/operator');
  // ya no están los botones Arriba / Medio / Abajo ni "Caja negra" sobre la vista previa
  await expect(page.locator('[data-right-column] [data-pos]')).toHaveCount(0);
  await expect(page.locator('[data-box-btn]')).toHaveCount(0);

  await page.locator('[data-look="box"]').click();
  await page.locator('[data-box-color="#0B2A5B"]').click();
  await expect(box).toHaveCSS('background-color', 'rgb(11, 42, 91)');
  await expect(page.locator('[data-right-column] [data-slide-content]')).toHaveCSS('background-color', 'rgb(11, 42, 91)'); // y en la vista previa

  await page.locator('[data-box-toggle]').click();
  await expect(box).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)');
  await page.locator('[data-box-toggle]').click();
  await expect(box).toHaveCSS('background-color', 'rgb(11, 42, 91)'); // recuerda el color elegido

  // el botón se abre y se cierra
  await expect(page.locator('[data-look-panel]')).toHaveCount(1);
  await page.locator('[data-look="box"]').click();
  await expect(page.locator('[data-look-panel]')).toHaveCount(0);
  await output.close();
});

test('la posición de la letra se elige en Ajustes', async ({ page, browser }) => {
  const output = await browser.newPage();
  await output.goto('/output/public');
  const text = output.getByText('uno');
  await page.goto('/operator');
  await page.locator('[data-settings-btn]').click();
  await page.locator('[data-settings-panel] [data-pos="bottom"]').click();
  await expect.poll(async () => (await text.boundingBox())!.y).toBeGreaterThan(1080 / 2);
  await page.locator('[data-settings-panel] [data-pos="top"]').click();
  await expect.poll(async () => (await text.boundingBox())!.y).toBeLessThan(1080 / 3);
  await output.close();
});

test('Transición letras: la letra nueva entra con el efecto elegido y la anterior se va', async ({ page, browser }) => {
  const output = await browser.newPage();
  await output.goto('/output/public');
  const layers = output.locator('[data-layer="text"]');
  await expect(layers).toHaveCount(1);
  await expect(layers).toHaveCSS('animation-name', 'none'); // sin transición elegida, como siempre

  await page.goto('/operator');
  await page.locator('[data-look="text"]').click();
  // elegir y esperar a que quede elegida: el cambio de proyección que sigue ya la encuentra puesta
  const choose = async (effect: string) => {
    const option = page.locator(`[data-text-transition="${effect}"]`);
    await option.click();
    await expect(option).toHaveCSS('background-color', 'rgb(255, 106, 26)');
  };
  await choose('fade');
  await api('projection/next');
  await expect(layers.last()).toHaveCSS('animation-name', 'tr-in-fade');
  await expect(layers).toHaveCount(1); // la anterior salió y se quitó
  await expect(output.locator('[data-slide-text]')).toHaveText('dos');

  // Limpiar la saca con la misma transición y al volver entra de nuevo
  await api('projection/clear', { on: true });
  await expect(layers).toHaveCount(0);
  await api('projection/clear', { on: false });
  await expect(output.locator('[data-slide-text]')).toHaveText('dos');

  // los versículos también, con otro efecto
  await choose('blur');
  await api('projection/live', { title: 'Juan 11', kind: 'bible', slides: [{ text: 'Jesús lloró.', reference: 'Juan 11:35 · RVR1960' }] });
  await expect(layers.last()).toHaveCSS('animation-name', 'tr-in-blur');
  await expect(layers).toHaveCount(1);
  await expect(output.locator('[data-slide-content]')).toContainText('Juan 11:35');

  // y se puede volver a "Ninguna"
  await choose('none');
  await api('projection/live', { title: 'Sublime gracia', kind: 'song', slides: [{ text: 'tres' }] });
  await expect(output.locator('[data-slide-text]')).toHaveText('tres');
  await expect(layers).toHaveCSS('animation-name', 'none');
  await output.close();
});

test('una canción se elimina con la ✕ de la lista, con dos clics', async ({ page }) => {
  const title = `Borrar ${Date.now()}`;
  const song = await api('songs', { title, lyrics: 'una estrofa' });
  await page.goto('/operator');
  await page.locator('[data-search]').fill(title);
  const row = page.locator('[data-result]', { hasText: title });
  await row.click(); // queda abierta en el centro
  await expect(page.locator('[data-slide-card]')).toHaveCount(1);

  const remove = row.locator('[data-delete-song]');
  await remove.click();
  await expect(remove).toHaveText('¿Borrar?'); // el primer clic solo pregunta
  await expect(row).toBeVisible();
  await remove.click();
  await expect(row).toHaveCount(0);
  await expect(page.locator('[data-slide-card]')).toHaveCount(0);
  expect((await fetch(`${base}/api/songs/${song.id}`)).status).toBe(404);
});
