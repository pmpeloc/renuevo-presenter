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
  await expect(page.locator('[data-look]')).toBeVisible(); // la salida pública sigue ahí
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

// Pedido del dueño (2026-12-17): carpetas de medios y hora en columnas que se estiran y se contraen
test('las carpetas y la hora del panel de medios se estiran, se contraen y se recuerda', async ({ page }) => {
  await page.goto('/operator');
  const folders = page.locator('[data-folders]');
  const clock = page.locator('[data-clock-panel]');
  expect((await box(folders)).width).toBe(250);
  await expect(page.locator('[data-operator-clock]')).toHaveText(/^\d{2}:\d{2}$/);

  const f = await box(folders);
  await drag(page, page.locator('[data-folders-resize]'), { x: f.x + 380 });
  expect(Math.abs((await box(folders)).width - 380)).toBeLessThan(8);

  const c = await box(clock);
  await drag(page, page.locator('[data-clock-resize]'), { x: c.x - 80 });
  expect((await box(clock)).width).toBeGreaterThan(c.width + 60);

  await page.locator('[data-folders] [data-folders-toggle]').click();
  await expect(folders).toHaveCount(0);
  await page.locator('[data-clock-panel] [data-clock-toggle]').click();
  await expect(clock).toHaveCount(0);
  await page.reload();
  await expect(folders).toHaveCount(0); // se recuerda
  await page.screenshot({ path: 'test-results/media-sides-collapsed.png' });

  await page.locator('[data-folders-toggle]').click();
  await page.locator('[data-clock-toggle]').click();
  await expect(folders).toBeVisible();
  await expect(clock).toBeVisible();
  await page.evaluate(() => ['renuevo-folders-width', 'renuevo-clock-width'].forEach((k) => localStorage.removeItem(k)));
});

test('barra de arriba: Ajustes a la izquierda, el nombre al medio y sin Atajos ni hora', async ({ page }) => {
  await page.goto('/operator');
  const settings = await box(page.locator('[data-settings-btn]'));
  const name = await box(page.locator('[data-app-name]'));
  expect(settings.x).toBeLessThan(40);
  expect(Math.abs(name.x + name.width / 2 - 1920 / 2)).toBeLessThan(4);
  await expect(page.locator('[data-shortcuts-btn]')).toHaveCount(0); // ahora está en Ajustes
  await page.screenshot({ path: 'test-results/topbar.png' });
});

test('Ajustes: secciones que se contraen, QR grande con código y sync cerrados, versión de otro color', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-settings-btn]').click();
  const qr = page.locator('[data-remote-qr]').first();
  await expect(qr).toBeVisible();
  // por defecto código y sincronización están contraídos: el QR ocupa ese lugar
  await expect(page.locator('[data-settings-code]')).toHaveCount(0);
  expect((await box(qr)).width).toBeGreaterThan(200);
  await page.screenshot({ path: 'test-results/ajustes-contraidos.png' });

  await page.locator('[data-collapse="code"]').click();
  await expect(page.locator('[data-settings-code]')).toBeVisible();
  expect((await box(qr)).width).toBeLessThan(120);
  await page.locator('[data-collapse="code"]').click();

  await page.locator('[data-collapse="screens"]').click();
  await expect(page.locator('[data-display-public]')).toHaveCount(0);
  await page.locator('[data-collapse="screens"]').click();
  await expect(page.locator('[data-display-public]')).toBeVisible();

  // la versión, abajo a la izquierda, cambia de color cada vez que se abre Ajustes
  const version = page.locator('[data-app-version]');
  const first = await version.evaluate((el) => getComputedStyle(el).color);
  const panel = await box(page.locator('[data-settings-panel]'));
  const v = await box(version);
  expect(v.x - panel.x).toBeLessThan(60);
  expect(panel.y + panel.height - v.y).toBeLessThan(80);
  await page.locator('[data-settings-close]').click();
  await page.locator('[data-settings-btn]').click();
  expect(await version.evaluate((el) => getComputedStyle(el).color)).not.toBe(first);

  // Atajos se abre desde Ajustes, encima
  await page.locator('[data-shortcuts-btn]').click();
  await expect(page.locator('[data-shortcuts-panel]')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-shortcuts-panel]')).toHaveCount(0);
  await expect(page.locator('[data-settings-panel]')).toBeVisible();
});

// Pedido del dueño (2026-12-19): título a la mitad y más bajo, formato en un botón que se
// despliega hacia abajo y ancho de la letra que se ajusta solo con el botón de abajo prendido.
test('editor de canciones: título a la mitad, formato desplegable y ancho de la letra ajustable', async ({ page }) => {
  await page.goto('/operator');
  await page.evaluate(() => localStorage.removeItem('renuevo-editor-lyrics-width-2'));
  await page.reload();
  await page.locator('[data-new-song]').click();
  const editor = await box(page.locator('[data-song-editor]'));
  const title = await box(page.locator('[data-title-input]'));
  expect(title.height).toBeLessThan(46);
  expect(title.width).toBeLessThan(editor.width * 0.55);
  // el formato vive arriba a la derecha, en la misma fila del título
  const menu = await box(page.locator('[data-format-menu-btn]'));
  expect(menu.x).toBeGreaterThan(title.x + title.width);
  expect(Math.abs(menu.y + menu.height / 2 - (title.y + title.height / 2))).toBeLessThan(4);
  await page.locator('[data-format-menu-btn]').click();
  const bar = await box(page.locator('[data-format-bar]'));
  expect(bar.y).toBeGreaterThan(menu.y + menu.height - 1); // se abre hacia abajo
  await page.locator('[data-lyrics-input]').click(); // tocar afuera lo cierra
  await expect(page.locator('[data-format-bar]')).toHaveCount(0);

  // el cuadro de la letra es más angosto que antes (la mitad) y no se arrastra sin el botón
  const lyrics = page.locator('[data-lyrics-input]');
  const before = await box(lyrics);
  expect(before.width).toBeLessThan(editor.width / 2 - 30);
  await expect(page.locator('[data-lyrics-resize]')).toHaveCount(0);
  await page.locator('[data-lyrics-width-btn]').click();
  await drag(page, page.locator('[data-lyrics-resize]'), { x: before.x + before.width - 100 });
  expect((await box(lyrics)).width).toBeLessThan(before.width - 80);
  const narrowed = (await box(lyrics)).width;
  await page.locator('[data-lyrics-width-btn]').click();
  await expect(page.locator('[data-lyrics-resize]')).toHaveCount(0);
  await page.screenshot({ path: 'test-results/song-editor.png' });
  await page.locator('[data-cancel-btn]').click();
  // se recuerda
  await page.locator('[data-new-song]').click();
  expect(Math.abs((await box(lyrics)).width - narrowed)).toBeLessThan(4);
  await page.locator('[data-cancel-btn]').click();
  await page.evaluate(() => localStorage.removeItem('renuevo-editor-lyrics-width-2'));
});

test('Ajustes: la sección Transmisión (OBS) da las dos direcciones para copiar', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-settings-btn]').click();
  await expect(page.locator('[data-obs-url]')).toHaveCount(0); // arranca contraída
  await page.locator('[data-collapse="obs"]').click();
  await expect(page.locator('[data-obs-url="fondo"]')).toHaveText(/^http:\/\/127\.0\.0\.1:\d+\/output\/obs$/);
  await expect(page.locator('[data-obs-url="letras"]')).toHaveText(/^http:\/\/127\.0\.0\.1:\d+\/output\/obs\?fondo=no$/);
  // otra compu: por el nombre de esta (no cambia con la IP) y con el código en la dirección
  await expect(page.locator('[data-obs-url="red-fondo"]')).toHaveText(/^http:\/\/[^/:]+:\d+\/output\/obs\?codigo=TU-CÓDIGO$/);
  await expect(page.locator('[data-obs-url="red-letras"]')).toHaveText(/\/output\/obs\?fondo=no&codigo=TU-CÓDIGO$/);
  await expect(page.locator('[data-obs-url="red-fondo"]')).not.toHaveText(/\d+\.\d+\.\d+\.\d+/);
  await page.screenshot({ path: 'test-results/settings-obs.png' });
  await page.locator('[data-collapse="obs"]').click();
  await page.keyboard.press('Escape');
});

test('los botones de agregar PowerPoint y HTML son naranjas con letras negras', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-left-list="slides"]').click();
  for (const selector of ['[data-add-pptx]', '[data-add-deck]']) {
    await expect(page.locator(selector)).toHaveCSS('background-color', 'rgb(255, 106, 26)');
    await expect(page.locator(selector)).toHaveCSS('color', 'rgb(19, 17, 16)');
  }
  await page.locator('[data-left-list="songs"]').click();
});

test('barra de medios: Tamaño junto a las pestañas, Agregar lejos del borde y sin el texto de arrastrar', async ({ page }) => {
  await page.goto('/operator');
  const images = await box(page.locator('[data-media-tab="image"]'));
  const size = await box(page.locator('[data-media-size]'));
  const add = await box(page.locator('[data-media-add]'));
  const panel = await box(page.locator('[data-media-panel]'));
  expect(size.x - (images.x + images.width)).toBeGreaterThan(20); // separado, no pegado
  expect(size.x - (images.x + images.width)).toBeLessThan(140);
  expect(add.x).toBeGreaterThan(size.x + size.width);
  expect(panel.x + panel.width - (add.x + add.width)).toBeGreaterThan(150); // ya no pegado a la derecha
  await expect(page.locator('[data-media-panel]').getByText('o arrastrá archivos acá')).toHaveCount(0);
});

test('al arrastrar archivos sobre los medios, se ocultan y el aviso queda en el medio', async ({ page }) => {
  await page.goto('/operator');
  const grid = page.locator('[data-media-grid]');
  const files = await page.evaluateHandle(() => {
    const transfer = new DataTransfer();
    transfer.items.add(new File(['x'], 'nada.txt', { type: 'text/plain' }));
    return transfer;
  });
  await grid.dispatchEvent('dragover', { dataTransfer: files });
  const hint = page.locator('[data-media-drop-hint]');
  await expect(hint).toBeVisible();
  await expect(grid).toHaveCSS('visibility', 'hidden');
  const h = await box(hint);
  const g = await box(grid);
  expect(Math.abs(h.x + h.width / 2 - (g.x + g.width / 2))).toBeLessThan(20);
  await page.screenshot({ path: 'test-results/media-drop.png' });
  await page.locator('[data-media-panel]').dispatchEvent('dragleave');
  await expect(hint).toHaveCount(0);
  await expect(grid).toHaveCSS('visibility', 'visible');
});

// Pedido del dueño (2026-12-20): Esc cierra Ajustes y las ventanas de letras sin bajar hasta Cerrar.
test('Esc cierra Ajustes; con Atajos encima, el primer Esc cierra solo Atajos', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-settings-btn]').click();
  await expect(page.locator('[data-settings-panel]')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-settings-panel]')).toHaveCount(0);

  await page.locator('[data-settings-btn]').click();
  await page.locator('[data-shortcuts-btn]').click();
  await expect(page.locator('[data-shortcuts-panel]')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-shortcuts-panel]')).toHaveCount(0);
  await expect(page.locator('[data-settings-panel]')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-settings-panel]')).toHaveCount(0);
});

test('Esc cierra el editor de canciones, pero con cambios sin guardar no los tira', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-new-song]').click();
  await expect(page.locator('[data-song-editor]')).toBeVisible();
  // el menú Formato usa Esc primero: lo cierra y el editor sigue
  await page.locator('[data-format-menu-btn]').click();
  await expect(page.locator('[data-format-bar]')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-format-bar]')).toHaveCount(0);
  await expect(page.locator('[data-song-editor]')).toBeVisible();
  // con cambios sin guardar, Esc no cierra
  await page.locator('[data-title-input]').fill('Cancion de prueba Esc');
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-song-editor]')).toBeVisible();
  // sin cambios, Esc cierra
  await page.locator('[data-title-input]').fill('');
  await page.locator('[data-lyrics-input]').fill('');
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-song-editor]')).toHaveCount(0);
});

test('Ajustes muestra el monitor de recursos en un renglón y cuenta los frenos', async ({ page }) => {
  const send = (body: unknown) =>
    fetch('http://127.0.0.1:7788/api/telemetry', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  expect((await send({ kind: 'salida', ms: 2100 })).ok).toBe(true);
  await page.goto('/operator');
  await expect(page.locator('[data-monitor]')).toHaveCount(0); // en la pantalla principal no aparece
  await page.locator('[data-settings-btn]').click();
  const line = page.locator('[data-monitor]');
  await expect(line).toContainText(/Procesador \d+ % .*Memoria libre [\d,]+ GB · Frenos: [1-9]/, { timeout: 12_000 });
  await expect(line).toHaveAttribute('title', /2,1 s · salida/);
  await page.screenshot({ path: 'test-results/monitor.png' });
});
