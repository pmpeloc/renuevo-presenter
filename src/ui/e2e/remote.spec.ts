import { expect, test } from '@playwright/test';

const base = 'http://127.0.0.1:7788';

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

test.use({ viewport: { width: 390, height: 844 } });

test('el remoto opera la proyección desde un celular', async ({ page }) => {
  await api('service/clear');
  const song = await api('songs', { title: `Remoto ${Date.now()}`, lyrics: 'uno\n\ndos\n\ntres' });
  await api('service', { kind: 'song', refId: song.id, title: song.title });
  await api('projection/black', { on: false });
  await api('projection/clear', { on: false });

  await page.goto('/remote');
  const chip = page.locator('[data-remote-chip]', { hasText: song.title });
  await expect(chip).toBeVisible();
  await chip.click();

  await expect(page.locator('[data-remote-pill]')).toHaveText('1/3');
  await expect(page.locator('[data-remote-slide]')).toHaveCount(3);

  await page.locator('[data-remote-next]').click();
  await expect(page.locator('[data-remote-pill]')).toHaveText('2/3');
  await page.locator('[data-remote-slide]').nth(2).click();
  await expect(page.locator('[data-remote-pill]')).toHaveText('3/3');
  await page.locator('[data-remote-prev]').click();
  await expect(page.locator('[data-remote-pill]')).toHaveText('2/3');

  await page.locator('[data-remote-black]').click();
  await expect(page.locator('[data-remote-black]')).toHaveCSS('background-color', 'rgb(255, 106, 26)');
  await page.screenshot({ path: 'test-results/remote.png' });
  await api('projection/black', { on: false });
});

test('en una notebook el remoto usa columna lateral, más miniaturas y el teclado', async ({ browser }) => {
  await api('service/clear');
  const song = await api('songs', { title: `Notebook ${Date.now()}`, lyrics: 'uno\n\ndos\n\ntres' });
  await api('service', { kind: 'song', refId: song.id, title: song.title });
  await api('projection/clear', { on: false });

  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  await page.goto('/remote');
  await page.locator('[data-remote-chip]', { hasText: song.title }).click();
  await expect(page.locator('[data-remote-pill]')).toHaveText('1/3');

  // servicio en columna a la izquierda, diapositivas a la derecha (más columnas que en el celular)
  const sidebar = await page.locator('[data-remote-sidebar]').boundingBox();
  const grid = await page.locator('[data-remote-slides]').boundingBox();
  expect(sidebar!.x + sidebar!.width).toBeLessThanOrEqual(grid!.x + 1);
  const columns = await page.locator('[data-remote-slides]').evaluate((el) => getComputedStyle(el).gridTemplateColumns.split(' ').length);
  expect(columns).toBeGreaterThanOrEqual(3);
  await expect(page.locator('[data-remote-next]')).toContainText('Siguiente');
  await expect(page.locator('[data-remote-next]')).toHaveCSS('background-color', 'rgb(255, 106, 26)');

  // las flechas avanzan; mientras se escribe un pasaje, no
  await page.keyboard.press('ArrowRight');
  await expect(page.locator('[data-remote-pill]')).toHaveText('2/3');
  await page.locator('[data-remote-passage]').fill('Juan');
  await page.locator('[data-remote-passage]').press('ArrowRight');
  await page.locator('[data-remote-passage]').press('Space');
  await expect(page.locator('[data-remote-pill]')).toHaveText('2/3');
  await page.screenshot({ path: 'test-results/remote-notebook.png' });
});

test('el remoto proyecta un pasaje buscado', async ({ page }) => {
  await page.goto('/remote');
  await page.locator('[data-remote-passage]').fill('jn 3 17');
  await page.locator('[data-remote-passage]').press('Enter');
  await expect(page.locator('[data-remote-pill]')).toContainText('2/');
});

test('desde el remoto se agrega una letra nueva y queda lista para proyectar', async ({ page }) => {
  const title = `Celu ${Date.now()}`;
  await page.goto('/remote');
  await page.locator('[data-remote-tab-songs]').click();
  await page.locator('[data-remote-new-song]').click();
  await page.locator('[data-title-input]').fill(title);
  await page.locator('[data-lyrics-input]').fill('primera\n\nsegunda');
  await page.locator('[data-save-btn]').click();

  // aparece sola en la lista, sin recargar
  await page.locator('[data-remote-song-search]').fill(title);
  const song = page.locator('[data-remote-song]', { hasText: title });
  await expect(song).toBeVisible();
  await song.click();
  await expect(page.locator('[data-remote-pill]')).toHaveText('1/2');
});

test('desde el remoto se sube un archivo a los medios de la compu', async ({ page }) => {
  const name = `celu-${Date.now()}.png`;
  // png mínimo válido de 1x1
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
  const unique = Buffer.concat([png, Buffer.from(name)]); // bytes extra: hash distinto en cada corrida

  await page.goto('/remote');
  await page.locator('[data-remote-tab-media]').click();
  await page.locator('[data-remote-upload-input]').setInputFiles({ name, mimeType: 'image/png', buffer: unique });

  await expect(page.locator('[data-remote-upload-status]')).toContainText('Listo');
  const images = (await (await fetch(`${base}/api/media?kind=image`)).json()) as { originalName: string }[];
  expect(images.some((m) => m.originalName === name)).toBe(true);
});

test('la línea naranja estira, achica y oculta la lista de canciones y las diapositivas', async ({ page }) => {
  const song = await api('songs', { title: `Lista ${Date.now()}`, lyrics: 'uno\n\ndos\n\ntres' });
  await api('projection/live', { id: song.id, title: song.title, kind: 'song', slides: [{ text: 'uno' }, { text: 'dos' }, { text: 'tres' }] });
  await page.goto('/remote');
  await page.locator('[data-remote-tab-songs]').click();
  const list = page.locator('[data-remote-list]');
  const handle = page.locator('[data-remote-list-handle]');
  const slides = page.locator('[data-remote-slides]');
  const height = async (locator: typeof list) => (await locator.boundingBox())?.height ?? 0;
  const dragTo = async (y: number) => {
    const from = (await handle.boundingBox())!;
    await page.mouse.move(195, from.y + from.height / 2);
    await page.mouse.down();
    await page.mouse.move(195, y, { steps: 6 });
    await page.mouse.up();
  };
  await expect(list).toBeVisible();
  expect(await height(list)).toBe(220);
  // la línea está justo debajo de la lista y es naranja
  const listBox = (await list.boundingBox())!;
  expect(Math.abs((await handle.boundingBox())!.y - (listBox.y + listBox.height))).toBeLessThan(12);
  await expect(handle.locator('div').first()).toHaveCSS('background-color', 'rgb(255, 106, 26)');

  // arrastrar hacia abajo agranda la lista y achica las diapositivas
  const slidesBefore = await height(slides);
  await dragTo((await handle.boundingBox())!.y + 13 + 100);
  expect(Math.abs((await height(list)) - 320)).toBeLessThan(4);
  expect(Math.abs(slidesBefore - (await height(slides)) - 100)).toBeLessThan(4);

  // hasta abajo de todo: las diapositivas quedan ocultas y los botones siguen en su lugar
  await dragTo(840);
  expect(await height(slides)).toBeLessThanOrEqual(24); // solo le queda su margen: no se ve ninguna
  const next = (await page.locator('[data-remote-next]').boundingBox())!;
  expect(next.y + next.height).toBeLessThanOrEqual(844);
  await page.screenshot({ path: 'test-results/remote-list-max.png' });

  // hasta arriba: la lista se oculta y las diapositivas ocupan todo
  await dragTo(60);
  await expect(list).toBeHidden();
  expect(await height(slides)).toBeGreaterThan(slidesBefore + 200);
  await page.screenshot({ path: 'test-results/remote-list-hidden.png' });

  // queda así al volver a entrar; un toque en la línea la muestra de nuevo y otro la oculta
  await page.reload();
  await page.locator('[data-remote-tab-songs]').click();
  await expect(list).toBeHidden();
  await handle.click();
  await expect(list).toBeVisible();
  await page.screenshot({ path: 'test-results/remote-list.png' });
  await handle.click();
  await expect(list).toBeHidden();
});

test('desde el remoto se cambia el fondo', async ({ page }) => {
  const name = `fondo-${Date.now()}.png`;
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
  await api('projection/background', { mediaId: null });

  await page.goto('/remote');
  await page.locator('[data-remote-tab-media]').click();
  await page.locator('[data-remote-upload-input]').setInputFiles({ name, mimeType: 'image/png', buffer: Buffer.concat([png, Buffer.from(name)]) });

  // aparece solo en la lista cuando la compu termina de optimizarlo
  const thumb = page.locator(`[data-remote-background][title="${name}"]`);
  await expect(thumb).toBeVisible({ timeout: 20_000 });
  await thumb.click();
  await expect(thumb.locator('[data-remote-background-on]')).toBeVisible();
  await page.screenshot({ path: 'test-results/remote-fondos.png' });
  // y es lo que sale por la pantalla
  const output = await page.context().newPage();
  await output.goto('/output/public');
  await expect(output.locator('img[data-background]')).toHaveAttribute('src', /\/media\/.+\.webp/);

  // tocarlo de nuevo lo saca
  await thumb.click();
  await expect(thumb.locator('[data-remote-background-on]')).toHaveCount(0);
  await expect(output.locator('[data-background]')).toHaveCount(0);
  await output.close();
});

test('el editor LAN crea una canción', async ({ page }) => {
  const title = `LAN ${Date.now()}`;
  await page.goto('/editor');
  await page.locator('[data-editor-new]').click();
  await page.locator('[data-title-input]').fill(title);
  await page.locator('[data-lyrics-input]').fill('línea uno\n\nlínea dos');
  await page.locator('[data-save-btn]').click();

  await page.locator('[data-editor-search]').fill(title);
  await expect(page.locator('[data-editor-song]', { hasText: title })).toBeVisible();
  await page.screenshot({ path: 'test-results/editor-lan.png' });
});
