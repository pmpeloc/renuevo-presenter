import { expect, test, type Locator, type Page } from '@playwright/test';

const box = async (locator: Locator) => (await locator.boundingBox())!;

// arrastra una manija desde su centro hasta (x, y) de la ventana
async function drag(page: Page, handle: Locator, to: { x?: number; y?: number }) {
  const from = await box(handle);
  const start = { x: from.x + from.width / 2, y: from.y + from.height / 2 };
  await page.mouse.move(start.x, start.y);
  await page.mouse.down();
  await page.mouse.move(to.x ?? start.x, to.y ?? start.y, { steps: 5 });
  await page.mouse.up();
}

test('las columnas del operador se estiran y achican arrastrando sus bordes, y se recuerda', async ({ page }) => {
  await page.goto('/operator');
  const left = page.locator('[data-left-column]');
  const right = page.locator('[data-right-column]');
  expect((await box(left)).width).toBe(350); // como siempre, hasta que se toque

  // columna izquierda (canciones / diapositivas): más ancha
  await drag(page, page.locator('[data-left-resize]'), { x: 500 });
  expect(Math.abs((await box(left)).width - 500)).toBeLessThan(6);

  // columna derecha (pantallas): más ancha, y las vistas previas crecen con ella
  const previewBefore = (await box(page.locator('[data-stage-mini-current]'))).width;
  await drag(page, page.locator('[data-right-resize]'), { x: 1920 - 600 });
  expect(Math.abs((await box(right)).x - (1920 - 600))).toBeLessThan(6);
  expect((await box(page.locator('[data-stage-mini-current]'))).width).toBeGreaterThan(previewBefore + 100);

  await page.screenshot({ path: 'test-results/layout-resized.png' });

  // nada se pisa: la grilla del centro sigue entre las dos columnas
  const tabs = await box(page.locator('[data-tab="songs"]'));
  expect(tabs.x).toBeGreaterThanOrEqual((await box(left)).x + (await box(left)).width);

  await page.reload();
  expect(Math.abs((await box(left)).width - 500)).toBeLessThan(6);
  expect(Math.abs((await box(right)).x - (1920 - 600))).toBeLessThan(6);
});

test('el servicio es una ventana flotante: se mueve, no bloquea el resto y se recuerda', async ({ page }) => {
  await fetch('http://127.0.0.1:7788/api/service/clear', { method: 'POST' });
  const title = `Flotante ${Date.now()}`;
  const song = (await (await fetch('http://127.0.0.1:7788/api/songs', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ title, lyrics: 'uno\n\ndos' }),
  })).json()) as { id: string };
  await fetch('http://127.0.0.1:7788/api/service', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ kind: 'song', refId: song.id, title }),
  });

  await page.goto('/operator');
  const win = page.locator('[data-service-window]');
  const toggle = page.locator('[data-service-toggle]');
  await expect(win).toHaveCount(0); // cerrada hasta que se pide: no ocupa lugar
  await expect(toggle).toHaveText('Servicio · 1');
  // el botón está en la columna izquierda, arriba de Canciones / Diapositivas
  const column = await box(page.locator('[data-left-column]'));
  const button = await box(toggle);
  expect(button.x).toBeGreaterThanOrEqual(column.x);
  expect(button.x + button.width).toBeLessThanOrEqual(column.x + column.width);
  expect(button.y + button.height).toBeLessThanOrEqual((await box(page.locator('[data-left-list="songs"]'))).y);
  await toggle.click();
  await expect(win).toBeVisible();
  await expect(win.locator('[data-service-item]')).toHaveText(new RegExp(title));

  // se mueve desde la barra de título
  const titleBar = await box(page.locator('[data-service-title]'));
  await page.mouse.move(titleBar.x + 60, titleBar.y + 12);
  await page.mouse.down();
  await page.mouse.move(titleBar.x + 60 + 400, titleBar.y + 12 + 250, { steps: 6 });
  await page.mouse.up();
  const moved = await box(win);
  expect(Math.abs(moved.x - (titleBar.x + 400))).toBeLessThan(6);
  expect(Math.abs(moved.y - (titleBar.y + 250))).toBeLessThan(6);

  // con la ventana abierta se sigue operando todo lo demás, y no se cierra
  await page.locator('[data-search]').fill(title);
  await page.locator('[data-result]', { hasText: title }).click();
  await expect(page.locator('[data-slide-card]')).toHaveCount(2);
  await page.locator('[data-tab="bible"]').click();
  await expect(win).toBeVisible();
  // elegir un ítem del servicio lo abre en su pestaña
  await win.locator('[data-service-item]').click();
  await expect(page.locator('[data-slide-card]')).toHaveCount(2);
  await page.screenshot({ path: 'test-results/service-window.png' });

  // abierta y en su lugar al volver a entrar; se cierra con su ✕ o con el botón
  await page.reload();
  await expect(win).toBeVisible();
  const again = await box(win);
  expect(Math.abs(again.x - moved.x)).toBeLessThan(3);
  expect(Math.abs(again.y - moved.y)).toBeLessThan(3);
  await page.locator('[data-service-close]').click();
  await expect(win).toHaveCount(0);
  await toggle.click();
  await expect(win).toBeVisible();
  await toggle.click();
  await expect(win).toHaveCount(0);
});

test('la vista previa del escenario se minimiza y se vuelve a mostrar', async ({ page }) => {
  await page.goto('/operator');
  const preview = page.locator('[data-stage-preview]');
  const toggle = page.locator('[data-stage-toggle]');
  await expect(preview).toBeVisible();
  await toggle.click();
  await expect(preview).toHaveCount(0);
  await expect(page.locator('[data-look="box"]')).toBeVisible(); // la salida pública sigue ahí
  await page.reload();
  await expect(preview).toHaveCount(0); // se recuerda
  await page.screenshot({ path: 'test-results/stage-collapsed.png' });
  await toggle.click();
  await expect(preview).toBeVisible();
});

test('un botón cambia la lista de canciones por la de diapositivas', async ({ page }) => {
  await page.goto('/operator');
  await expect(page.locator('[data-search]')).toBeVisible();
  await page.locator('[data-left-list="slides"]').click();
  await expect(page.locator('[data-search]')).toHaveCount(0);
  await expect(page.locator('[data-add-pptx]')).toBeVisible();
  await expect(page.locator('[data-add-deck]')).toBeVisible();
  await expect(page.locator('[data-presentations]')).toBeVisible();
  await page.screenshot({ path: 'test-results/left-slides.png' });
  await page.reload();
  await expect(page.locator('[data-presentations]')).toBeVisible(); // se recuerda
  await page.locator('[data-left-list="songs"]').click();
  await expect(page.locator('[data-search]')).toBeVisible();
});

// Reporte del dueño: al achicar la columna, "Importar" y "+ Nueva" quedaban fijos y se cortaban;
// y al subir mucho el panel de videos, el cartel de sincronización tapaba la lista.
test('la columna izquierda se acomoda al ancho y al alto que le queden', async ({ page }) => {
  // el estado de la sincronización ya no vive en la columna: va arriba, compacto
  await page.route('**/api/sync/status', (route) =>
    route.fulfill({ json: { offline: true, lastSync: null, pending: 87, conflicts: 0, storageBytes: 0, storageLimitBytes: 0 } }),
  );
  await page.goto('/operator');
  const column = page.locator('[data-left-column]');
  const sync = page.locator('[data-sync-label]');
  await expect(sync).toHaveText('Sin conexión · 87');
  await expect(page.locator('[data-sync]')).toHaveAttribute('title', 'Sin conexión · 87 pendientes');
  expect((await box(sync)).y).toBeLessThan(64); // en la barra de arriba
  await expect(column.locator('[data-sync-label]')).toHaveCount(0);

  // columna angosta: los botones bajan a otro renglón en vez de cortarse
  await drag(page, page.locator('[data-left-resize]'), { x: 5 });
  const narrow = await box(column);
  expect(narrow.width).toBe(240);
  for (const selector of ['[data-search]', '[data-open-import]', '[data-new-song]', '[data-left-list="slides"]']) {
    const b = await box(page.locator(selector));
    expect(b.x).toBeGreaterThanOrEqual(narrow.x);
    expect(b.x + b.width).toBeLessThanOrEqual(narrow.x + narrow.width);
  }
  expect((await box(page.locator('[data-search]'))).width).toBeGreaterThan(140); // se puede escribir
  await page.locator('[data-left-list="slides"]').click();
  for (const selector of ['[data-add-pptx]', '[data-add-deck]']) {
    const b = await box(page.locator(selector));
    expect(b.x + b.width).toBeLessThanOrEqual(narrow.x + narrow.width);
  }
  await page.locator('[data-left-list="songs"]').click();

  // panel de videos subido al máximo: la lista de canciones conserva un alto útil
  // (la columna se desplaza entera) en vez de quedar aplastada bajo los botones
  await drag(page, page.locator('[data-media-resize]'), { y: 70 });
  expect((await box(column)).height).toBeLessThan(200);
  expect((await box(page.locator('[data-song-list]'))).height).toBeGreaterThanOrEqual(132);
  expect(await column.evaluate((el) => el.scrollHeight > el.clientHeight)).toBe(true);
  await page.screenshot({ path: 'test-results/left-column-short.png' });
});

test('las columnas no se pueden achicar hasta desaparecer', async ({ page }) => {
  await page.goto('/operator');
  await drag(page, page.locator('[data-left-resize]'), { x: 5 });
  expect((await box(page.locator('[data-left-column]'))).width).toBe(240);
  await drag(page, page.locator('[data-right-resize]'), { x: 1915 });
  expect((await box(page.locator('[data-right-column]'))).width).toBeGreaterThanOrEqual(280);
});

test.describe('pantalla chica', () => {
  test.use({ viewport: { width: 911, height: 465 } });

  test('con zoom, el borde de la columna sigue al mouse', async ({ page }) => {
    await page.goto('/operator');
    await drag(page, page.locator('[data-left-resize]'), { x: 300 });
    const left = await box(page.locator('[data-left-column]'));
    expect(Math.abs(left.x + left.width - 300)).toBeLessThan(6);
  });
});
