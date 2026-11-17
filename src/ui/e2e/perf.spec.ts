import { expect, test } from '@playwright/test';

const base = 'http://127.0.0.1:7788';
async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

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
