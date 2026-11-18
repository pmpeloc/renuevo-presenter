import { expect, test } from '@playwright/test';

const base = 'http://127.0.0.1:7788';
async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

// cuenta cada vez que alguien mide un texto (el ajuste de letra lee scrollHeight)
const countMeasurements = (page: import('@playwright/test').Page) =>
  page.evaluate(() => {
    const w = window as unknown as { reads: number };
    w.reads = 0;
    const descriptor = Object.getOwnPropertyDescriptor(Element.prototype, 'scrollHeight')!;
    Object.defineProperty(Element.prototype, 'scrollHeight', {
      get() {
        w.reads++;
        return descriptor.get!.call(this);
      },
    });
  });
const measurements = (page: import('@playwright/test').Page) => page.evaluate(() => (window as unknown as { reads: number }).reads);

// Reporte del dueño: al editar la letra en vivo "se tilda y no deja usar el teclado". Cada tecla
// rearmaba la vista previa del editor y volvía a medir la letra (12 mediciones por tecla): en
// una compu lenta que además está proyectando un video, escribir quedaba atrás del teclado.
test('escribir en el editor no rearma la vista previa con cada tecla, solo al hacer una pausa', async ({ page }) => {
  const slides = Array.from({ length: 40 }, (_, i) => `estrofa ${i + 1} con una línea bastante larga\nsegunda línea de la estrofa ${i + 1}\ntercera línea\ncuarta línea`);
  const title = `Editor ${Date.now()}`;
  const song = await api('songs', { title, lyrics: slides.join('\n\n') });
  await api('projection/live', { id: song.id, title, kind: 'song', slides: slides.map((text) => ({ text })) });
  await api('projection/clear', { on: true }); // el caso del reporte: en vivo y con Limpiar

  await page.goto('/operator');
  await page.locator('[data-search]').fill(title);
  await page.locator('[data-result]', { hasText: title }).click();
  await page.locator('[data-edit-song]').click();
  const input = page.locator('[data-lyrics-input]');
  await expect(input).toHaveValue(/estrofa 40/);
  const firstPreview = page.locator('[data-song-editor] [data-slide-text]').first();
  await expect(firstPreview).toContainText('estrofa 1 con una línea');
  await page.waitForTimeout(300); // que termine el ajuste inicial

  await input.click();
  await input.evaluate((el: HTMLTextAreaElement) => el.setSelectionRange(9, 9)); // dentro de la primera estrofa
  await countMeasurements(page);
  await page.keyboard.type('hola mundo');
  expect(await measurements(page)).toBe(0); // mientras se escribe no se mide nada
  await expect(input).toHaveValue(/^estrofa 1hola mundo con una línea/); // y no se pierde ninguna tecla

  // al dejar de escribir, la vista previa se pone al día sola
  await expect(firstPreview).toContainText('estrofa 1hola mundo con una línea');
  // guardar enseguida después de escribir guarda lo último, aunque la vista previa no haya llegado
  await page.keyboard.type('!');
  await page.locator('[data-save-btn]').click();
  await expect(page.locator('[data-song-editor]')).toHaveCount(0);
  const saved = (await (await fetch(`${base}/api/songs/${song.id}`)).json()) as { lyrics: string };
  expect(saved.lyrics.startsWith('estrofa 1hola mundo! con una línea')).toBe(true);
  await api('projection/clear', { on: false });
});

// Reporte del dueño: desde que la letra se ajusta sola, la pantalla "se tilda" al tocar
// Limpiar. Cada acción volvía a medir TODAS las miniaturas de la grilla (≈300 mediciones con
// 40 diapositivas, cerca de 1 s en una compu lenta). Solo debe medirse lo que cambió.
test('tocar Limpiar o pasar de diapositiva no vuelve a medir las miniaturas de la grilla', async ({ page }) => {
  const slides = Array.from({ length: 40 }, (_, i) => `estrofa ${i + 1} con una línea bastante larga para ocupar\nsegunda línea de la estrofa número ${i + 1}\ntercera línea que también es larga\ncuarta línea para llenar el cuadro`);
  const title = `Perf ${Date.now()}`;
  const song = await api('songs', { title, lyrics: slides.join('\n\n') });
  await api('projection/live', { id: song.id, title, kind: 'song', slides: slides.map((text) => ({ text })) });
  await api('projection/clear', { on: false });

  await page.goto('/operator');
  await page.locator('[data-search]').fill(title);
  await page.locator('[data-result]', { hasText: title }).click();
  await expect(page.locator('[data-slide-card]')).toHaveCount(40);
  await page.waitForTimeout(300); // que termine el ajuste inicial de las 40 miniaturas

  // cuenta cada vez que alguien mide un texto (el ajuste de letra lee scrollHeight)
  await page.evaluate(() => {
    const w = window as unknown as { reads: number };
    w.reads = 0;
    const descriptor = Object.getOwnPropertyDescriptor(Element.prototype, 'scrollHeight')!;
    Object.defineProperty(Element.prototype, 'scrollHeight', {
      get() {
        w.reads++;
        return descriptor.get!.call(this);
      },
    });
  });
  const measuredDuring = async (action: () => Promise<void>) => {
    await page.evaluate(() => ((window as unknown as { reads: number }).reads = 0));
    await action();
    await page.evaluate(() => new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve, 0))));
    return page.evaluate(() => (window as unknown as { reads: number }).reads);
  };
  const orange = 'rgb(255, 106, 26)';

  // menos de una medición por miniatura: la grilla no se tocó (solo las vistas previas)
  expect(await measuredDuring(async () => {
    await page.locator('[data-clear-btn]').click();
    await expect(page.locator('[data-clear-btn]')).toHaveCSS('background-color', orange);
  })).toBeLessThan(40);
  expect(await measuredDuring(async () => {
    await page.locator('[data-clear-btn]').click();
    await expect(page.locator('[data-clear-btn]')).not.toHaveCSS('background-color', orange);
  })).toBeLessThan(40);
  expect(await measuredDuring(async () => {
    await page.keyboard.press('ArrowRight');
    await expect(page.locator('[data-live-pill]')).toContainText('2/40');
  })).toBeLessThan(40);
});
