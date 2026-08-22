import { expect, test } from '@playwright/test';

const base = 'http://127.0.0.1:7788';

async function api(path: string, body: unknown = {}, method = 'POST') {
  const response = await fetch(`${base}/api/${path}`, {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

test.beforeEach(async () => {
  await api('service/clear');
});

test('crear canción, buscarla, agregarla al servicio y proyectarla', async ({ page }) => {
  const title = `E2E Canción ${Date.now()}`;
  await page.goto('/operator');

  await page.locator('[data-new-song]').click();
  await page.locator('[data-title-input]').fill(title);
  await page.locator('[data-lyrics-input]').fill('primera línea\nsegunda línea\n\ntercer slide');
  await page.locator('[data-save-btn]').click();

  await page.locator('[data-search]').fill(title.slice(4, 16));
  const result = page.locator('[data-result]', { hasText: title });
  await expect(result).toBeVisible();
  await result.locator('[data-add-to-service]').click();

  const serviceItem = page.locator('[data-service-item]', { hasText: title });
  await expect(serviceItem).toBeVisible();
  await serviceItem.click();

  const cards = page.locator('[data-slide-card]');
  await expect(cards).toHaveCount(2);
  await cards.nth(1).click();
  await expect(page.locator('[data-live-pill]')).toContainText(`${title} · 2/2`);
  await expect(cards.nth(1).locator('[data-live-chip]')).toBeVisible();
  // regresión: proyectar una canción recién creada no debe mostrar el banner de versión nueva
  await expect(page.locator('[data-stale-banner]')).toBeHidden();
  await page.screenshot({ path: 'test-results/operator-live.png' });
});

test('editar la canción en vivo muestra el banner y Actualizar mantiene la posición', async ({ page }) => {
  const title = `E2E Vivo ${Date.now()}`;
  const song = await api('songs', { title, lyrics: 'a\n\nb\n\nc' });
  await api('projection/live', {
    id: song.id,
    title,
    kind: 'song',
    slides: [{ text: 'a' }, { text: 'b' }, { text: 'c' }],
    index: 1,
  });

  await page.goto('/operator');
  await expect(page.locator('[data-live-pill]')).toContainText('2/3');
  await expect(page.locator('[data-stale-banner]')).toBeHidden();

  await api(`songs/${song.id}`, { title, lyrics: 'x\n\na\n\nb\n\nc' }, 'PUT');
  await expect(page.locator('[data-stale-banner]')).toBeVisible();
  await page.screenshot({ path: 'test-results/operator-banner.png' });

  await page.locator('[data-update-live]').click();
  await expect(page.locator('[data-live-pill]')).toContainText('3/4');
  await expect(page.locator('[data-stale-banner]')).toBeHidden();
});

test('quitar un ítem y vaciar el servicio', async ({ page }) => {
  const a = await api('songs', { title: `E2E Uno ${Date.now()}`, lyrics: 'x' });
  const b = await api('songs', { title: `E2E Dos ${Date.now()}`, lyrics: 'y' });
  await api('service', { kind: 'song', refId: a.id, title: a.title });
  await api('service', { kind: 'song', refId: b.id, title: b.title });

  await page.goto('/operator');
  const items = page.locator('[data-service-item]');
  await expect(items).toHaveCount(2);

  await items.first().locator('[data-remove-item]').click();
  await expect(items).toHaveCount(1);

  await page.locator('[data-clear-service]').click();
  await page.locator('[data-clear-service]').click();
  await expect(items).toHaveCount(0);
});
