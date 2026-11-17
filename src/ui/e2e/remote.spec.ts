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
