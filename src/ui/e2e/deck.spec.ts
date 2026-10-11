import { expect, test } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const base = 'http://127.0.0.1:7788';
const folder = resolve('test-results/e2e-deck-html');

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
}

// deck mínimo que cumple el contrato: .slide + aside.notes + #N/hashchange
const deckHtml = `<!doctype html><html><head><title>Deck E2E</title>
<style>.slide{display:none}.slide.active{display:block}.notes{display:none}</style></head><body>
<section class="slide"><h1>Uno</h1><aside class="notes"><p>Primer apunte</p></aside></section>
<section class="slide"><h1>Dos</h1><aside class="notes"><ul><li>Punto A</li><li>Punto B</li></ul></aside></section>
<section class="slide"><h1>Tres</h1><aside class="notes"><p>Tercer apunte</p></aside></section>
<script>
const show = () => {
  const n = Math.max(1, parseInt(location.hash.slice(1)) || 1);
  document.querySelectorAll('.slide').forEach((s, i) => s.classList.toggle('active', i === n - 1));
  document.body.dataset.slide = String(n);
};
addEventListener('hashchange', show); show();
</script></body></html>`;

test.beforeAll(() => {
  mkdirSync(resolve(folder, 'img'), { recursive: true });
  writeFileSync(resolve(folder, 'index.html'), deckHtml);
  writeFileSync(resolve(folder, 'notas.html'), '<html><body>bosquejo aparte</body></html>');
  writeFileSync(resolve(folder, 'img/a.txt'), 'x');
});

test('subir una carpeta HTML, proyectarla y verla en la vista moderador', async ({ page, browser }) => {
  await api('service/clear');
  await api('projection/black', { on: false });
  await api('projection/clear', { on: false });

  await page.goto('/operator');
  await page.locator('[data-deck-input]').setInputFiles(folder);
  const item = page.locator('[data-service-item]', { hasText: 'Deck E2E' });
  await expect(item).toBeVisible();
  // al terminar la carga ya se ven las diapositivas y la 1 sale en vivo, sin buscarla en el servicio
  const cards = page.locator('[data-deck-card]');
  await expect(cards).toHaveCount(3);
  await expect(cards.nth(0).locator('[data-live-chip]')).toBeVisible();
  await item.click();
  await expect(cards).toHaveCount(3);
  await cards.nth(1).click();
  await expect(cards.nth(1).locator('[data-live-chip]')).toBeVisible();

  const output = await browser.newPage();
  await output.goto('/output/public');
  const frame = output.frameLocator('[data-deck-frame]');
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '2');

  const phone = await browser.newPage({ viewport: { width: 390, height: 844 } });
  await phone.goto('/remote');
  await expect(phone.locator('[data-moderator-notes]')).toContainText('• Punto A');
  await expect(phone.locator('[data-moderator-thumb]')).toHaveCount(3);

  // cambiar de diapositiva no debe recrear las miniaturas (cada iframe es el deck completo)
  await phone.locator('[data-moderator-thumb] iframe').first().evaluate((el) => ((el as unknown as { keep: boolean }).keep = true));
  await phone.locator('[data-remote-next]').click();
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Tercer apunte');
  expect(await phone.locator('[data-moderator-thumb] iframe').first().evaluate((el) => (el as unknown as { keep?: boolean }).keep)).toBe(true);
  // la salida pública sigue al deck solo por hashchange (sin recargar)
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '3');
  await phone.screenshot({ path: 'test-results/deck-moderator.png' });

  await phone.locator('[data-moderator-thumb]').nth(0).click();
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Primer apunte');
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '1');
});
