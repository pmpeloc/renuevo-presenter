import { expect, test } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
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

const defaultDisplay = { position: 'middle', blackBox: true, fontFamily: 'Outfit', sizeVh: 10 };

test.afterEach(async () => {
  await api('projection/black', { on: false });
  await api('projection/display', defaultDisplay); // los ajustes quedan guardados: no dejarlos para otros tests
});

test('las vistas previas del editor de canciones muestran el fondo en uso', async ({ page }) => {
  await uploadFile(`e2e-${Date.now()}.png`, 'image/png', makePng());
  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const thumb = page.locator('[data-media-thumb][data-status="ready"]').first();
  await expect(thumb).toBeVisible({ timeout: 20_000 });
  await thumb.click();
  await expect(thumb.locator('[data-in-use]')).toBeVisible();

  await page.locator('[data-new-song]').click();
  await page.locator('[data-lyrics-input]').fill('uno\n\ndos');
  const backgrounds = page.locator('[data-song-editor] [data-editor-preview-bg]');
  await expect(backgrounds).toHaveCount(2);
  await expect(backgrounds.first()).toHaveAttribute('src', /\/media\/.+\.webp/);
  await page.screenshot({ path: 'test-results/editor-preview-bg.png' });
  await page.locator('[data-cancel-btn]').click();
  await api('projection/background', { mediaId: null });
});

test('la salida OBS con fondo muestra el fondo en uso y sin fondo no', async ({ page }) => {
  await uploadFile(`e2e-${Date.now()}.png`, 'image/png', makePng());
  const list = async () => (await (await fetch(`${base}/api/media?kind=image`)).json()) as { id: string; status: string }[];
  await expect.poll(async () => (await list()).some((m) => m.status === 'ready'), { timeout: 20_000 }).toBe(true);
  await api('projection/background', { mediaId: (await list()).find((m) => m.status === 'ready')!.id });

  await page.goto('/output/obs');
  await expect(page.locator('[data-background]')).toHaveAttribute('src', /\/media\/.+\.webp/);
  await page.goto('/output/obs?fondo=no');
  await expect(page.locator('[data-page="obs"]')).toBeVisible();
  await expect(page.locator('[data-background]')).toHaveCount(0);
  await api('projection/background', { mediaId: null });
});

test('el video de fondo en la salida OBS va sin sonido y sigue la posición del proyector', async ({ page }) => {
  const list = (await (await fetch(`${base}/api/media?kind=video`)).json()) as { id: string; status: string }[];
  const ready = list.find((m) => m.status === 'ready');
  test.skip(!ready, 'sin video listo en la base de e2e');
  await api('projection/background', { mediaId: ready!.id });
  await page.goto('/output/obs');
  const video = page.locator('video[data-background]');
  await expect(video).toHaveCount(1);
  expect(await video.evaluate((v: HTMLVideoElement) => v.muted)).toBe(true);
  // el proyector informa su posición: la salida OBS salta ahí si se desfasó
  await video.evaluate((v: HTMLVideoElement) => new Promise((r) => (v.readyState >= 1 ? r(null) : v.addEventListener('loadedmetadata', () => r(null), { once: true }))));
  const duration = await video.evaluate((v: HTMLVideoElement) => v.duration);
  const target = Math.min(1.5, duration / 2);
  await api('projection/video-position', { time: target, duration });
  await expect.poll(() => video.evaluate((v: HTMLVideoElement, t) => Math.abs(v.currentTime - t) < 0.6, target)).toBe(true);
  await api('projection/background', { mediaId: null });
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

// sube el archivo (si ya estaba, el host lo reconoce por contenido) y espera a que quede listo
async function readyMediaId(file: string, kind: 'video' | 'image'): Promise<string> {
  const data = readFileSync(file);
  const hash = createHash('sha256').update(data).digest('hex');
  await uploadFile(file.split(/[\\/]/).pop()!, kind === 'video' ? 'video/mp4' : 'image/png', data);
  let id = '';
  await expect
    .poll(async () => {
      const list = (await (await fetch(`${base}/api/media?kind=${kind}`)).json()) as { id: string; hash: string; status: string }[];
      const media = list.find((m) => m.hash === hash);
      id = media?.id ?? '';
      return media?.status;
    }, { timeout: 60_000 })
    .toBe('ready');
  return id;
}

test('un video vertical (tipo TikTok) se ve entero, sin recortar; uno horizontal sigue llenando la pantalla', async ({ page }) => {
  const vertical = resolve('test-results/e2e-vertical.mp4');
  if (!existsSync(vertical)) {
    execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', 'testsrc=duration=1:size=270x480:rate=30', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', vertical]);
  }
  await api('projection/black', { on: false });

  await api('projection/background', { mediaId: await readyMediaId(vertical, 'video') });
  await page.goto('/output/public');
  const video = page.locator('video[data-background]');
  await expect(video).toHaveCSS('object-fit', 'contain');
  // entero: el video ocupa todo el alto y queda centrado
  const shown = await video.evaluate((el: HTMLVideoElement) => ({ ratio: el.videoWidth / el.videoHeight, box: el.getBoundingClientRect().height }));
  expect(shown.ratio).toBeLessThan(1);
  expect(shown.box).toBe(1080);

  // los costados no quedan negros: detrás va el mismo video llenando la pantalla, borroso y apagado
  const fill = page.locator('[data-background-fill]');
  await expect(fill).toBeVisible();
  await expect(fill).toHaveCSS('object-fit', 'cover');
  await expect(fill).toHaveCSS('opacity', '0.5');
  const painted = () =>
    fill.evaluate((el: HTMLCanvasElement) => {
      const { data } = el.getContext('2d')!.getImageData(0, 0, el.width, el.height);
      return { vertical: el.height > el.width, lit: data.some((value, i) => i % 4 !== 3 && value > 40) };
    });
  await expect.poll(painted).toEqual({ vertical: true, lit: true });
  await page.screenshot({ path: 'test-results/public-video-vertical.png' });

  // el operador ve lo mismo en su vista previa
  const operator = await page.context().newPage();
  await operator.goto('/operator');
  await expect(operator.locator('[data-preview-background]')).toHaveCSS('object-fit', 'contain');
  await expect(operator.locator('[data-preview-fill]')).toHaveCSS('object-fit', 'cover');
  await operator.screenshot({ path: 'test-results/operator-video-vertical.png' });
  await operator.close();

  // al cambiar a un video horizontal vuelve a llenar la pantalla
  const horizontal = resolve('test-results/e2e-horizontal.mp4');
  if (!existsSync(horizontal)) {
    execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', 'testsrc=duration=1:size=480x270:rate=30', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', horizontal]);
  }
  await api('projection/background', { mediaId: await readyMediaId(horizontal, 'video') });
  await expect(video).toHaveCSS('object-fit', 'cover');
  await expect(fill).toBeHidden(); // el horizontal ya llena la pantalla: sin relleno
  await api('projection/background', { mediaId: null });
});

test('la vista previa muestra el video de fondo en movimiento, a la par de la salida, y se puede apagar', async ({ page, browser }) => {
  // 6 segundos: alcanza para comprobar que la vista previa sigue a la salida
  const long = resolve('test-results/e2e-largo.mp4');
  if (!existsSync(long)) {
    execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', 'testsrc=duration=6:size=480x270:rate=30', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', long]);
  }
  const mediaId = await readyMediaId(long, 'video');
  await api('projection/black', { on: false });
  await api('projection/outputs', { on: true });
  await api('projection/clear', { on: false });
  await api('projection/background', { mediaId });

  await page.goto('/operator');
  const preview = page.locator('video[data-preview-video]');
  // usa la copia chica (180p), no el video grande
  await expect(preview).toHaveAttribute('src', /\/media\/[0-9a-f]+\.preview\.mp4$/, { timeout: 30_000 });
  await expect.poll(() => preview.evaluate((el: HTMLVideoElement) => el.videoHeight), { timeout: 30_000 }).toBe(180);
  await expect.poll(() => preview.evaluate((el: HTMLVideoElement) => !el.paused && el.currentTime > 0)).toBe(true);
  await page.screenshot({ path: 'test-results/preview-video.png' });

  // la salida salta al segundo 4,5 (por ejemplo, la barra del operador): la vista previa la sigue
  const output = await browser.newPage();
  await output.goto('/output/public');
  const projected = output.locator('video[data-background]');
  await expect.poll(() => projected.evaluate((el: HTMLVideoElement) => el.readyState)).toBeGreaterThanOrEqual(2);
  await projected.evaluate((el: HTMLVideoElement) => el.pause()); // quieta: la comparación no depende del reloj
  await api('projection/video-seek', { time: 4.5 });
  await expect.poll(() => projected.evaluate((el: HTMLVideoElement) => el.currentTime)).toBeCloseTo(4.5, 0);
  await projected.evaluate((el: HTMLVideoElement) => el.dispatchEvent(new Event('timeupdate'))); // informa su posición
  await expect.poll(() => preview.evaluate((el: HTMLVideoElement) => el.currentTime)).toBeGreaterThan(4.3);
  await output.close();

  // en una compu lenta se apaga desde Ajustes: vuelve la miniatura fija, y queda así
  await page.locator('[data-settings-btn]').click();
  await page.locator('[data-animated-preview]').uncheck();
  await page.locator('[data-settings-close]').click();
  await expect(preview).toHaveCount(0);
  await expect(page.locator('img[data-preview-background]')).toHaveAttribute('src', /\.jpg$/);
  await page.reload();
  await expect(page.locator('img[data-preview-background]')).toBeVisible();
  await expect(preview).toHaveCount(0);
  await api('projection/background', { mediaId: null });
});

test('el atajo del fondo lo saca y lo vuelve a poner', async ({ page }) => {
  const horizontal = resolve('test-results/e2e-horizontal.mp4');
  if (!existsSync(horizontal)) {
    execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', 'testsrc=duration=1:size=480x270:rate=30', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', horizontal]);
  }
  const mediaId = await readyMediaId(horizontal, 'video');
  await api('projection/black', { on: false });
  await api('projection/background', { mediaId });

  await page.goto('/operator');
  await page.locator('[data-settings-btn]').click();
  await page.locator('[data-shortcuts-btn]').click();
  await page.locator('[data-shortcut="background"]').click();
  await page.keyboard.press('F4');
  await page.locator('[data-shortcuts-close]').click();
  await page.locator('[data-settings-close]').click();

  const current = page.locator('[data-current-bg]');
  await expect(current).toBeVisible();
  await page.keyboard.press('F4');
  await expect(current).toHaveCount(0);
  await page.keyboard.press('F4');
  await expect(current).toBeVisible();
  await expect(page.locator('[data-media-thumb] [data-in-use]')).toHaveCount(1); // es el mismo fondo

  // también vuelve el que se sacó con el botón "Quitar"
  await page.locator('[data-clear-bg]').click();
  await expect(current).toHaveCount(0);
  await page.keyboard.press('F4');
  await expect(current).toBeVisible();
  await api('projection/background', { mediaId: null });
});

test('eliminar un medio pide confirmación y lo saca del panel', async ({ page }) => {
  const name = `borrar-${Date.now()}.png`;
  await uploadFile(name, 'image/png', makePng());

  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const thumb = page.locator('[data-media-thumb][data-status="ready"]', { hasText: name });
  await expect(thumb).toBeVisible({ timeout: 20_000 });

  await thumb.locator('[data-media-delete]').click();
  await expect(thumb).toBeVisible(); // primer clic solo pregunta
  await expect(thumb.locator('[data-media-delete]')).toHaveText('¿Eliminar?');
  await thumb.locator('[data-media-delete]').click();

  await expect(thumb).toHaveCount(0);
});

test('buscar por nombre encuentra en todas las carpetas, primero el exacto, y se limpia', async ({ page }) => {
  const word = `busq${Date.now()}`;
  const upload = async (name: string) => {
    await uploadFile(name, 'image/png', makePng());
    await page.waitForTimeout(20); // el color de makePng sale del reloj
  };
  await upload(`${word} de Navidad.png`);
  await upload(`Canción ${word}.png`);
  await upload(`${word}.png`);
  const images = (await (await fetch(`${base}/api/media?kind=image`)).json()) as { id: string; originalName: string }[];
  const folder = await api('media/folders', { name: `Carpeta ${word}` });
  const inside = images.find((m) => m.originalName === `Canción ${word}.png`)!;
  await fetch(`${base}/api/media/${inside.id}/folder`, {
    method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ folderId: folder.id }),
  });

  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const thumbs = page.locator('[data-media-thumb]');
  const search = page.locator('[data-media-search]');
  await search.fill(word.toUpperCase());
  await expect(thumbs).toHaveCount(3);
  await expect(thumbs.first()).toHaveAttribute('title', `${word}.png`);
  await search.fill(`${word} cancion`); // sin tilde, en otro orden y guardada en una carpeta
  await expect(thumbs).toHaveCount(1);
  await search.fill(`${word} nada`);
  await expect(thumbs).toHaveCount(0);
  await expect(page.locator('[data-media-grid]')).toContainText('No hay imágenes con ese nombre.');

  await search.press('Escape');
  await expect(search).toHaveValue('');
  await expect.poll(() => thumbs.count()).toBeGreaterThanOrEqual(3);

  // tocar una carpeta sale de la búsqueda y la abre
  await search.fill('navidad');
  await page.locator(`[data-folder="${folder.id}"]`).click();
  await expect(search).toHaveValue('');
  await expect(thumbs).toHaveCount(1);
  await fetch(`${base}/api/media/folders/${folder.id}`, { method: 'DELETE' });
});

test('carpetas: crear, renombrar, mover un medio adentro, reordenar y borrar', async ({ page }) => {
  const name = `encarpetar-${Date.now()}.png`;
  await uploadFile(name, 'image/png', makePng());
  const stamp = Date.now();

  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const thumb = page.locator('[data-media-thumb]', { hasText: name });
  await expect(thumb).toBeVisible({ timeout: 20_000 });

  // crear: queda abierta y lista para escribirle el nombre
  await page.locator('[data-folder-add]').click();
  await page.locator('[data-folder-name-input]').fill(`Fondos ${stamp}`);
  await page.locator('[data-folder-name-input]').press('Enter');
  const folder = page.locator('[data-folder]', { hasText: `Fondos ${stamp}` });
  await expect(folder).toBeVisible();
  await expect(thumb).toHaveCount(0); // carpeta nueva: vacía

  // mover el medio arrastrándolo desde "Todos"
  await page.locator('[data-folder-all]').click();
  await thumb.dragTo(folder);
  await folder.click();
  await expect(thumb).toBeVisible();

  // renombrar
  await folder.locator('[data-folder-rename]').click();
  await page.locator('[data-folder-name-input]').fill(`Navidad ${stamp}`);
  await page.locator('[data-folder-name-input]').press('Enter');
  const renamed = page.locator('[data-folder]', { hasText: `Navidad ${stamp}` });
  await expect(renamed).toBeVisible();

  // subir: pasa a ser la primera de la lista
  const before = await page.locator('[data-folder]').allInnerTexts();
  if (before.length > 1) {
    for (let i = 0; i < before.length; i++) await renamed.locator('[data-folder-up]').click();
    await expect(page.locator('[data-folder]').first()).toContainText(`Navidad ${stamp}`);
  }

  // borrar la carpeta (con confirmación) no borra el medio
  await renamed.locator('[data-folder-delete]').click();
  await renamed.locator('[data-folder-delete]').click();
  await expect(renamed).toHaveCount(0);
  await expect(thumb).toBeVisible(); // volvió a "Todos"
});

test('el panel de medios se estira con el mouse y la lista baja en vertical', async ({ page }) => {
  await page.goto('/operator');
  const panel = page.locator('[data-media-panel]');
  const before = (await panel.boundingBox())!;

  const handle = (await page.locator('[data-media-resize]').boundingBox())!;
  await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
  await page.mouse.down();
  await page.mouse.move(handle.x + handle.width / 2, handle.y - 150, { steps: 5 });
  await page.mouse.up();

  const after = (await panel.boundingBox())!;
  expect(Math.round(after.height - before.height)).toBeGreaterThan(130);
  const grid = page.locator('[data-media-grid]');
  await expect(grid).toHaveCSS('flex-wrap', 'wrap');
  await expect(grid).toHaveCSS('overflow-y', 'auto');
  await expect(grid).toHaveCSS('overflow-x', 'hidden');
});

test('la cola procesa aunque haya proyección activa', async ({ page }) => {
  // decisión del dueño (2026-08-22): la optimización nunca bloquea; corre con prioridad baja
  await api('projection/black', { on: false });
  await api('projection/live', { title: 'Activa', kind: 'song', slides: [{ text: 'x' }] });

  await uploadFile(`activa-${Date.now()}.png`, 'image/png', makePng());

  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  await expect(page.locator('[data-media-thumb]', { hasText: 'En cola' })).toHaveCount(0, { timeout: 20_000 });
});

// Pedido del dueño: "Video en loop" era un cartel; ahora son dos botones, Loop y Silenciar.
test('el video de fondo tiene un botón para repetirlo y otro para silenciarlo', async ({ page, browser }) => {
  const horizontal = resolve('test-results/e2e-horizontal.mp4');
  if (!existsSync(horizontal)) {
    execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', 'testsrc=duration=1:size=480x270:rate=30', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', horizontal]);
  }
  const mediaId = await readyMediaId(horizontal, 'video');
  await api('projection/display', defaultDisplay);
  await api('projection/black', { on: false });
  await api('projection/outputs', { on: true });
  await api('projection/background', { mediaId });

  const output = await browser.newPage();
  await output.goto('/output/public');
  const video = output.locator('video[data-background]');
  const flags = () => video.evaluate((el: HTMLVideoElement) => ({ loop: el.loop, muted: el.muted }));
  await expect.poll(flags).toEqual({ loop: true, muted: false }); // como siempre: en loop y con sonido

  await page.goto('/operator');
  await expect(page.locator('[data-current-bg]')).toHaveText('Video');
  const orange = 'rgb(255, 106, 26)'; // el botón prendido
  await expect(page.locator('[data-video-loop]')).toHaveCSS('background-color', orange);
  await expect(page.locator('[data-video-mute]')).not.toHaveCSS('background-color', orange);
  await page.locator('[data-video-mute]').click();
  await expect(page.locator('[data-video-mute]')).toHaveCSS('background-color', orange);
  await expect.poll(flags).toEqual({ loop: true, muted: true });
  await page.locator('[data-video-loop]').click();
  await expect(page.locator('[data-video-loop]')).not.toHaveCSS('background-color', orange);
  await expect.poll(flags).toEqual({ loop: false, muted: true });
  await expect(page.locator('video[data-preview-video]')).not.toHaveAttribute('loop', ''); // la vista previa tampoco se repite

  // sin loop, el video llega al final y se queda ahí
  await video.evaluate((el: HTMLVideoElement) => el.play()); // el navegador de pruebas no arranca solo un video con sonido
  await expect.poll(() => video.evaluate((el: HTMLVideoElement) => el.ended), { timeout: 10_000 }).toBe(true);
  // al volver a prender el loop arranca de nuevo, y al sacar el silencio vuelve a sonar
  await page.locator('[data-video-loop]').click();
  await expect(page.locator('[data-video-loop]')).toHaveCSS('background-color', orange);
  await expect.poll(() => video.evaluate((el: HTMLVideoElement) => el.loop && !el.ended)).toBe(true);
  await page.locator('[data-video-mute]').click();
  await expect.poll(flags).toEqual({ loop: true, muted: false });

  await output.close();
  await api('projection/background', { mediaId: null });
});

test('Transición medios: el fondo nuevo entra con el efecto elegido y el anterior se va', async ({ page, browser }) => {
  const ids: string[] = [];
  for (const color of ['red', 'blue']) {
    const file = resolve(`test-results/e2e-fondo-${color}.png`);
    if (!existsSync(file)) execFileSync(ffmpeg, ['-y', '-f', 'lavfi', '-i', `color=c=${color}:size=64x36`, '-frames:v', '1', file]);
    ids.push(await readyMediaId(file, 'image'));
  }
  await api('projection/display', defaultDisplay);
  await api('projection/black', { on: false });
  await api('projection/outputs', { on: true });
  await api('projection/background', { mediaId: ids[0] });

  const output = await browser.newPage();
  await output.goto('/output/public');
  const layers = output.locator('[data-layer="media"]');
  const background = output.locator('[data-background]');
  await expect(background).toBeVisible();
  await expect(layers).toHaveCSS('animation-name', 'none'); // sin transición elegida, como siempre
  const first = await background.getAttribute('src');

  await page.goto('/operator');
  await page.locator('[data-look]').click();
  await page.locator('[data-media-transition="fade"]').click();
  await expect(page.locator('[data-media-transition="fade"]')).toHaveCSS('background-color', 'rgb(255, 106, 26)'); // ya quedó elegida
  await api('projection/background', { mediaId: ids[1] });
  await expect(layers.last()).toHaveCSS('animation-name', 'tr-in-fade');
  await expect(layers).toHaveCount(1); // el anterior salió y se quitó
  expect(await background.getAttribute('src')).not.toBe(first);

  await output.close();
  await api('projection/background', { mediaId: null });
});

test('Opciones: ocupa el lugar de la hora y ordena recién al aplicar, solo donde se eligió', async ({ page }) => {
  const stamp = Date.now();
  const names = [`${stamp} b.png`, `${stamp} a.png`];
  for (const name of names) await uploadFile(name, 'image/png', makePng());
  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const mine = page.locator('[data-media-thumb][data-status="ready"]', { hasText: String(stamp) });
  await expect(mine).toHaveCount(2, { timeout: 20_000 });
  await expect(mine.first()).toContainText(names[1]); // lo último que se subió

  await page.locator('[data-media-options-toggle]').click();
  await expect(page.locator('[data-operator-clock]')).toHaveCount(0);
  await page.getByLabel('Por nombre (A-Z)').check();
  await page.getByLabel('Más viejos primero').check();
  await page.getByLabel('Solo imágenes').check();
  await expect(mine.first()).toContainText(names[1]); // todavía nada cambió
  await page.screenshot({ path: 'test-results/media-options.png' });
  await page.locator('[data-media-options-apply]').click();
  await expect(mine.first()).toContainText(names[0]);
  await expect(page.locator('[data-operator-clock]')).toBeVisible();
  expect(await page.evaluate(() => [localStorage.getItem('renuevo-video-order'), localStorage.getItem('renuevo-image-order')])).toEqual([null, '1']);

  // Esc cierra sin aplicar, y lo aplicado se recuerda
  await page.locator('[data-media-options-toggle]').click();
  await page.getByLabel('Más nuevos primero').check();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-operator-clock]')).toBeVisible();
  await page.reload();
  await page.locator('[data-media-tab="image"]').click();
  await expect(mine.first()).toContainText(names[0]);

  // más usados: el que se puso de fondo pasa adelante
  const listed = (await (await fetch(`${base}/api/media?kind=image`)).json()) as { id: string; originalName: string }[];
  const used = listed.find((m) => m.originalName === names[1])!;
  await api('projection/background', { mediaId: used.id });
  await api('projection/background', { mediaId: null });
  await page.locator('[data-media-options-toggle]').click();
  await page.getByLabel('Más usados primero').check();
  await page.locator('[data-media-options-apply]').click();
  await expect(mine.first()).toContainText(names[1]);
});

test('clic derecho en un archivo: pone etiquetas que filtran la lista, sin carpetas', async ({ page }) => {
  const stamp = Date.now();
  const name = `clic-${stamp}.png`;
  const other = `otra-${stamp}.png`;
  await uploadFile(name, 'image/png', makePng());
  await uploadFile(other, 'image/png', makePng());
  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click();
  const thumb = page.locator('[data-media-thumb][data-status="ready"]', { hasText: name });
  const otherThumb = page.locator('[data-media-thumb]', { hasText: other });
  await expect(thumb).toBeVisible({ timeout: 20_000 });

  // cancelar no guarda nada
  const menu = page.locator('[data-media-menu]');
  await thumb.click({ button: 'right' });
  await expect(menu.getByText('CARPETA')).toHaveCount(0);
  await menu.locator('[data-media-tag-input]').fill('no se guarda');
  await page.keyboard.press('Escape');
  await expect(menu).toHaveCount(0);

  await thumb.click({ button: 'right' });
  await menu.locator('[data-media-tag-input]').fill(`lento ${stamp}`);
  const box = (await menu.boundingBox())!;
  expect(box.y).toBeGreaterThanOrEqual(0);
  expect(box.y + box.height).toBeLessThanOrEqual(1080);
  await page.screenshot({ path: 'test-results/media-menu.png' });
  await menu.locator('[data-media-menu-accept]').click(); // lo escrito cuenta aunque no se tocó Agregar

  await expect(thumb.locator('[data-thumb-tags]')).toHaveText(`lento ${stamp}`);
  await page.locator(`[data-media-tags] [data-media-tag="lento ${stamp}"]`).click();
  await expect(otherThumb).toHaveCount(0);
  await expect(thumb).toBeVisible();
  await page.screenshot({ path: 'test-results/media-tag-filter.png' });
  await page.locator(`[data-media-tags] [data-media-tag="lento ${stamp}"]`).click();
  await expect(otherThumb).toBeVisible();

  // sacar la etiqueta: desaparece el filtro
  await thumb.click({ button: 'right' });
  await menu.locator(`[data-media-tag="lento ${stamp}"]`).click();
  await menu.locator('[data-media-menu-accept]').click();
  await expect(thumb.locator('[data-thumb-tags]')).toHaveCount(0);
});

test('Ordenar: clic derecho en Imágenes, se recuadran varias y se arrastran juntas a una carpeta', async ({ page }) => {
  const stamp = Date.now();
  for (const n of [1, 2, 3]) await uploadFile(`${stamp} orden-${n}.png`, 'image/png', makePng());
  const folder = await api('media/folders', { name: `Fondos ${stamp}` });
  await page.goto('/operator');
  await page.locator('[data-media-tab="image"]').click({ button: 'right' });
  await expect(page.locator('[data-media-tab="image"]')).toHaveCSS('color', 'rgb(255, 106, 26)'); // y pasa a esa lista
  await page.screenshot({ path: 'test-results/sort-menu.png' });
  await page.locator('[data-sort-open]').click();
  const sorter = page.locator('[data-sorter]');
  const items = sorter.locator('[data-sort-item]', { hasText: `${stamp} orden-` });
  await expect(items).toHaveCount(3);

  // clic derecho apretado: recuadra las dos primeras
  const a = (await items.nth(0).boundingBox())!;
  const b = (await items.nth(1).boundingBox())!;
  await page.mouse.move(a.x + 20, a.y + 20);
  await page.mouse.down({ button: 'right' });
  await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: 6 });
  await page.screenshot({ path: 'test-results/sort-box.png' });
  await page.mouse.up({ button: 'right' });
  await expect(sorter.locator('[data-sorter-status]')).toHaveText('2 elegidos');

  // y se arrastran juntas, también con el derecho
  const target = (await sorter.locator(`[data-sort-folder="${folder.id}"]`).boundingBox())!;
  await page.mouse.move(b.x + 30, b.y + 30);
  await page.mouse.down({ button: 'right' });
  await page.mouse.move(target.x + 60, target.y + 15, { steps: 8 });
  await expect(page.locator('[data-sorter-ghost]')).toHaveText('Mover 2');
  await page.screenshot({ path: 'test-results/sort-drag.png' });
  await page.mouse.up({ button: 'right' });
  await expect(sorter.locator('[data-sorter-status]')).toHaveText(`Se movieron 2 a «Fondos ${stamp}».`);
  await sorter.locator(`[data-sort-folder="${folder.id}"]`).click();
  await expect(sorter.locator('[data-sort-item]')).toHaveCount(2);

  // de a una, con el izquierdo, y para sacarla de la carpeta
  const one = (await sorter.locator('[data-sort-item]').first().boundingBox())!;
  const none = (await sorter.locator('[data-sort-folder="none"]').boundingBox())!;
  await page.mouse.move(one.x + 30, one.y + 30);
  await page.mouse.down();
  await page.mouse.move(none.x + 60, none.y + 15, { steps: 8 });
  await page.mouse.up();
  await expect(sorter.locator('[data-sort-item]')).toHaveCount(1);
  await page.keyboard.press('Escape');
  await expect(sorter).toHaveCount(0);
  await fetch(`${base}/api/media/folders/${folder.id}`, { method: 'DELETE' });
});

test('Predeterminar fondo: la tira se estira pareja y la canción sale con su video', async ({ page }) => {
  await uploadFile(`fondo-${Date.now()}.mp4`, 'video/mp4', readFileSync(resolve('test-results/e2e-video.mp4')));
  await expect.poll(async () => (await (await fetch(`${base}/api/media?kind=video`)).json()).some((m: { status: string }) => m.status === 'ready'), { timeout: 60_000 }).toBe(true);
  await api('projection/background', { mediaId: null });
  const title = `Con fondo ${Date.now()}`;
  await page.goto('/operator');
  await page.locator('[data-new-song]').click();
  await page.locator('[data-title-input]').fill(title);
  await page.locator('[data-lyrics-input]').fill('Primera parte\n\nSegunda parte\n\nTercera parte');
  await page.locator('[data-song-background-btn]').click();

  const strip = page.locator('[data-song-backgrounds]');
  const video = strip.locator('[data-song-background]').first();
  await expect(video).toBeVisible();
  const before = { strip: (await strip.boundingBox())!, video: (await video.boundingBox())! };
  expect(Math.round(before.strip.height)).toBe(113); // 3 cm
  await page.screenshot({ path: 'test-results/song-backgrounds.png' });

  // estirar: cada paso de la mano agranda el video esa misma medida
  const grip = (await page.locator('[data-song-backgrounds-resize]').boundingBox())!;
  const x = grip.x + grip.width / 2, y = grip.y + grip.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  for (const step of [20, 50, 110]) {
    await page.mouse.move(x, y + step);
    await expect.poll(async () => Math.round((await video.boundingBox())!.height - before.video.height)).toBe(step);
  }
  await page.mouse.move(x, y + 3000); // no tapa la letra
  await page.mouse.up();
  await expect(page.locator('[data-song-editor] [data-slide-text]').first()).toBeInViewport();
  await expect(video).toBeInViewport({ ratio: 0.9 });
  await page.screenshot({ path: 'test-results/song-backgrounds-big.png' });

  const hash = await video.getAttribute('data-song-background');
  await video.click();
  await expect(page.locator('[data-editor-preview-bg]').first()).toHaveAttribute('src', `/media/${hash}.jpg`);
  await page.locator('[data-song-background-clear]').click();
  await expect(video).toHaveAttribute('aria-pressed', 'false');
  await video.click();
  await page.locator('[data-save-btn]').click();
  await expect(page.locator('[data-song-editor]')).toHaveCount(0);

  const song = (await (await fetch(`${base}/api/songs?query=${encodeURIComponent(title)}`)).json())[0];
  await api('projection/live', { id: song.id, title, kind: 'song', slides: [{ text: 'Primera parte' }], index: 0 });
  await page.goto('/output/public');
  await expect(page.locator('video[data-background]')).toHaveAttribute('src', `/media/${hash}.mp4`);
  await api('projection/background', { mediaId: null });
  await fetch(`${base}/api/songs/${song.id}`, { method: 'DELETE' });
});
