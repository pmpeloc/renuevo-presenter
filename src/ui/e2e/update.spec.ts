import { expect, test } from '@playwright/test';

test('Buscar actualización: muestra el avance, el motivo si falla y ofrece reiniciar', async ({ page }) => {
  let status = { state: 'idle', target: null as string | null, progress: 0, problem: null as string | null };
  let checks = 0;
  await page.route('**/api/system/update', (route) => route.fulfill({ json: status }));
  await page.route('**/api/system/update/check', (route) => {
    checks++;
    status = { state: 'downloading', target: '9.9.9', progress: 40, problem: null };
    return route.fulfill({ status: 200 });
  });
  await page.goto('/operator');
  await page.getByRole('button', { name: 'Ajustes' }).click();
  const button = page.locator('[data-update-check]');
  const text = page.locator('[data-update-status]');

  await button.click();
  await expect(text).toHaveText('Bajando la v9.9.9: 40 %');
  await expect(button).toBeDisabled();
  expect(checks).toBe(1);
  await page.screenshot({ path: 'test-results/update.png' });

  status = { state: 'failed', target: '9.9.9', progress: 40, problem: 'Falló la conexión: revisá internet y probá de nuevo.' };
  await expect(text).toHaveText('No se pudo actualizar. Falló la conexión: revisá internet y probá de nuevo.');
  await expect(button).toBeEnabled();

  await page.route('**/api/system/info', async (route) => {
    const response = await route.fetch();
    await route.fulfill({ json: { ...(await response.json()), updateReady: '9.9.9' } });
  });
  status = { state: 'ready', target: '9.9.9', progress: 100, problem: null };
  await expect(page.locator('[data-settings-restart]')).toBeVisible();
});

test('una copia sin instalador avisa que no se actualiza sola', async ({ page }) => {
  await page.goto('/operator');
  await page.getByRole('button', { name: 'Ajustes' }).click();
  await page.locator('[data-update-check]').click();
  await expect(page.locator('[data-update-status]')).toContainText('no se actualiza sola');
});
