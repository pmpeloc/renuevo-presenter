import { expect, test } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const base = 'http://127.0.0.1:7788';
const fixture = resolve('test-results/e2e-deck.pptx');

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

test.beforeAll(() => {
  mkdirSync('test-results', { recursive: true });
  if (!existsSync(fixture)) {
    execFileSync('powershell', ['-ExecutionPolicy', 'Bypass', '-File', resolve('e2e/make-pptx.ps1'), '-Path', fixture, '-Slides', '3'], { timeout: 120_000 });
  }
});

test('subir un pptx lo agrega al servicio y se proyecta por diapositivas', async ({ page }) => {
  await api('service/clear');
  const form = new FormData();
  form.append('files', new File([readFileSync(fixture)], 'Anuncios E2E.pptx'));
  const upload = await fetch(`${base}/api/pptx/upload`, { method: 'POST', body: form });
  if (!upload.ok) throw new Error(`upload pptx: ${upload.status}`);
  const { count } = (await upload.json()) as { hash: string; count: number };
  expect(count).toBe(3);

  await page.goto('/operator');
  await page.locator('[data-service-toggle]').click(); // el servicio es una ventana aparte
  const item = page.locator('[data-service-item]', { hasText: 'Anuncios E2E.pptx' });
  await expect(item).toBeVisible();
  await item.click();

  const cards = page.locator('[data-pptx-card]');
  await expect(cards).toHaveCount(3);

  // también queda guardado en "Diapositivas", aunque se vacíe el servicio: se abre desde ahí
  await api('service/clear');
  await expect(item).toHaveCount(0);
  await page.locator('[data-tab="songs"]').click();
  await page.locator('[data-left-list="slides"]').click();
  await expect(page.locator('[data-presentation-group="pptx"]')).toHaveText('POWERPOINT');
  // (corridas anteriores dejan otros con el mismo nombre: el más nuevo va primero)
  const stored = page.locator('[data-presentation="pptx"]', { hasText: 'Anuncios E2E.pptx' }).first();
  await expect(stored).toBeVisible();
  await stored.click();
  await expect(cards).toHaveCount(3);
  // y con su "+" vuelve al servicio
  await stored.locator('[data-add-to-service]').click();
  await expect(item).toBeVisible();
  await cards.nth(1).click();
  await expect(page.locator('[data-live-pill]')).toContainText('Anuncios E2E.pptx · 2/3');
  await expect(cards.nth(1).locator('[data-live-chip]')).toBeVisible();
  await page.screenshot({ path: 'test-results/pptx-operator.png' });

  await page.goto('/output/public');
  const still = page.locator('[data-pptx-still]');
  await expect(still).toBeVisible();
  await expect(still).toHaveAttribute('src', /\/pptx\/.+\/2\.png/);

  await page.goto('/output/stage');
  await expect(page.locator('[data-stage-still]')).toBeVisible();
  await expect(page.locator('[data-clock]')).toHaveText(/^\d{2}:\d{2}$/);
  await page.screenshot({ path: 'test-results/pptx-stage.png' });
});

// Reporte del dueño: Limpiar no sacaba el PowerPoint, y ponerlo en vivo quitaba el video de fondo.
test('Limpiar oculta el PowerPoint y deja ver el fondo que estaba, que nunca se quitó', async ({ page, browser }) => {
  // un fondo cualquiera, listo para usar
  const name = `fondo-pptx-${Date.now()}.png`;
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
  const form = new FormData();
  form.append('files', new File([Buffer.concat([png, Buffer.from(name)])], name, { type: 'image/png' }));
  await fetch(`${base}/api/media/upload`, { method: 'POST', body: form });
  let mediaId = '';
  await expect
    .poll(async () => {
      const list = (await (await fetch(`${base}/api/media?kind=image`)).json()) as { id: string; originalName: string; status: string }[];
      const media = list.find((m) => m.originalName === name);
      mediaId = media?.id ?? '';
      return media?.status;
    }, { timeout: 20_000 })
    .toBe('ready');
  await api('projection/black', { on: false });
  await api('projection/outputs', { on: true });
  await api('projection/background', { mediaId });

  const stored = (await (await fetch(`${base}/api/pptx`)).json()) as { hash: string; title: string }[];
  await api('projection/pptx', { hash: stored[0].hash, title: stored[0].title, index: 0 });

  const output = await browser.newPage();
  await output.goto('/output/public');
  await page.goto('/operator');
  const still = output.locator('[data-pptx-still]');
  const background = output.locator('[data-background]');
  // en vivo: se ve la diapositiva; el fondo sigue cargado pero tapado y oculto (en pausa si es
  // un video): al volver no hay que cargarlo de nuevo, que era lo que trababa el cambio
  await expect(still).toBeVisible();
  await expect(background).toHaveCount(1);
  await expect(background).toBeHidden();
  await expect(page.locator('[data-current-bg]')).toBeVisible();
  await expect(page.locator('[data-preview-still]')).toBeVisible();

  // Limpiar: desaparece la diapositiva y se ve el fondo, en la salida y en la vista previa
  await page.locator('[data-clear-btn]').click();
  await expect(still).toHaveCount(0);
  await expect(background).toBeVisible();
  await expect(page.locator('[data-preview-still]')).toHaveCount(0);
  await expect(page.locator('[data-preview-background]')).toBeVisible();
  await page.screenshot({ path: 'test-results/pptx-cleared.png' });

  // Limpiar de nuevo: vuelve la diapositiva y tapa el fondo
  await page.locator('[data-clear-btn]').click();
  await expect(still).toBeVisible();
  await expect(background).toBeHidden();

  // Pedido del dueño (2026-12-17): tocar el fondo en Medios con el PowerPoint en vivo lo
  // muestra (antes había que poner una letra o un versículo); aunque ya fuera el fondo en uso
  await page.locator('[data-media-tab="image"]').click();
  await page.locator(`[data-media-thumb][title="${name}"]`).click();
  await expect(still).toHaveCount(0);
  await expect(background).toBeVisible();
  await expect(page.locator('[data-clear-btn]')).toHaveCSS('background-color', 'rgb(255, 106, 26)');

  await api('projection/clear', { on: false });
  await api('projection/background', { mediaId: null });
  await output.close();
});

test('un PowerPoint guardado se borra desde Diapositivas', async ({ page }) => {
  // nada de PowerPoint al aire (lo que se proyecta no se borra)
  await api('projection/live', { id: 'e2e-versiculo', title: 'Versículo', kind: 'bible', slides: [{ text: 'Porque de tal manera' }], index: 0 });

  await page.goto('/operator');
  await page.locator('[data-service-toggle]').click();
  await page.locator('[data-left-list="slides"]').click();
  const rows = page.locator('[data-presentation="pptx"]');
  await expect(rows.first()).toContainText('Anuncios E2E.pptx'); // el más nuevo: el del test de arriba
  await expect(page.locator('[data-service-item]', { hasText: 'Anuncios E2E.pptx' })).toHaveCount(1);
  const before = await rows.count();

  const remove = rows.first().locator('[data-delete-presentation]');
  await remove.click();
  await expect(remove).toHaveText('¿Borrar?'); // el primer clic solo pregunta
  await page.screenshot({ path: 'test-results/slides-delete.png' });
  await remove.click();
  await expect(rows).toHaveCount(before - 1);
  await expect(page.locator('[data-service-item]', { hasText: 'Anuncios E2E.pptx' })).toHaveCount(0); // tampoco queda en el servicio
});
