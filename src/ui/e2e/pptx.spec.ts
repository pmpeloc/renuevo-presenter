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
  const item = page.locator('[data-service-item]', { hasText: 'Anuncios E2E.pptx' });
  await expect(item).toBeVisible();
  await item.click();

  const cards = page.locator('[data-pptx-card]');
  await expect(cards).toHaveCount(3);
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
