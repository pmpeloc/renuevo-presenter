import { expect, test } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const base = 'http://127.0.0.1:7788';
const ffmpeg = resolve('../../tools/ffmpeg/ffmpeg.exe');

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

async function uploadFile(name: string, type: string, data: Buffer) {
  const form = new FormData();
  form.append('files', new File([data], name, { type }));
  const response = await fetch(`${base}/api/media/upload`, { method: 'POST', body: form });
  if (!response.ok) throw new Error(`upload: ${response.status}`);
  return response.json();
}

// png único por invocación (color derivado del reloj) para no chocar con el dedupe por hash
function makePng(): Buffer {
  const color = `0x${(Date.now() % 0xffffff).toString(16).padStart(6, '0')}`;
  const path = resolve(`test-results/e2e-${Date.now()}-${Math.random().toString(36).slice(2)}.png`);
  execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', `color=c=${color}:size=64x64`, '-frames:v', '1', path]);
  return readFileSync(path);
}

test.beforeAll(() => {
  mkdirSync('test-results', { recursive: true });
  if (!existsSync('test-results/e2e-video.mp4')) {
    execFileSync(ffmpeg, [
      '-y',
      '-f', 'lavfi', '-i', 'testsrc=duration=1:size=320x240:rate=30',
      '-f', 'lavfi', '-i', 'sine=frequency=440:duration=1',
      '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-shortest',
      resolve('test-results/e2e-video.mp4'),
    ]);
  }
});

test.beforeEach(async () => {
  // sin proyección activa, la cola procesa
  await api('projection/black', { on: true });
});

test.afterEach(async () => {
  await api('projection/black', { on: false });
});

test('subir una imagen la optimiza y sirve como fondo', async ({ page }) => {
  await uploadFile(`e2e-${Date.now()}.png`, 'image/png', makePng());

  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const thumb = page.locator('[data-media-thumb][data-status="ready"]').first();
  await expect(thumb).toBeVisible({ timeout: 20_000 });

  await thumb.click();
  await expect(thumb.locator('[data-in-use]')).toBeVisible();

  await page.goto('/output/public');
  const background = page.locator('[data-background]');
  await expect(background).toBeVisible();
  await expect(background).toHaveAttribute('src', /\/media\/.+\.webp/);
  await api('projection/background', { mediaId: null });
});

test('subir un video lo normaliza con progreso y queda en loop como fondo', async ({ page }) => {
  const data = readFileSync(resolve('test-results/e2e-video.mp4'));
  await uploadFile(`e2e-${Date.now()}.mp4`, 'video/mp4', data);

  await page.goto('/operator');
  await page.locator('[data-media-tab="video"]').click();
  const ready = page.locator('[data-media-thumb][data-status="ready"]').first();
  await expect(ready).toBeVisible({ timeout: 60_000 });

  await ready.click();
  await page.goto('/output/public');
  const video = page.locator('video[data-background]');
  await expect(video).toBeVisible();
  await expect(video).toHaveAttribute('src', /\/media\/.+\.mp4/);
  await expect(video).toHaveAttribute('loop', '');
  await page.screenshot({ path: 'test-results/public-video-bg.png' });
  await api('projection/background', { mediaId: null });
});

test('la cola no procesa mientras hay proyección activa', async ({ page }) => {
  // proyección activa: ítem en vivo y sin pantalla negra
  await api('projection/black', { on: false });
  await api('projection/live', { title: 'Activa', kind: 'song', slides: [{ text: 'x' }] });

  await uploadFile(`pausa-${Date.now()}.png`, 'image/png', makePng());

  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const pending = page.locator('[data-media-thumb]', { hasText: 'En cola' });
  await expect(pending.first()).toBeVisible();
  // sigue en cola tras un margen mayor al ciclo de la cola
  await page.waitForTimeout(6000);
  await expect(pending.first()).toBeVisible();

  // pantalla negra = ya no hay proyección activa: la cola arranca sola
  await api('projection/black', { on: true });
  await expect(page.locator('[data-media-thumb]', { hasText: 'En cola' })).toHaveCount(0, { timeout: 20_000 });
});
