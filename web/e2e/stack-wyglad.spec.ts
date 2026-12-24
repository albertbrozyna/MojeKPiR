import { expect, test } from '@playwright/test';
import { dostepnosc, wymagajStacku, zaloguj } from './support/stack';

test.describe('wygląd i menu', () => {
  wymagajStacku();

  for (const [paleta, nazwa] of [
    ['las', 'Las'],
    ['granat', 'Granat'],
    ['sliwka', 'Śliwka'],
    ['miedz', 'Miedź'],
  ] as const) {
    test(`paleta ${nazwa}: kontrast w trybie jasnym i ciemnym`, async ({ page }) => {
      await zaloguj(page);
      for (const tryb of ['Jasny', 'Ciemny']) {
        for (const pozycja of [tryb, nazwa]) {
          await page.getByRole('button', { name: 'Wygląd' }).click();
          await page.getByRole('menuitemradio', { name: pozycja }).click();
          await expect(page.getByRole('menu')).toHaveCount(0);
        }
        await expect(page.locator('html')).toHaveAttribute('data-paleta', paleta);
        for (const adres of ['/', '/kontrahenci', '/firma']) {
          await page.goto(adres);
          await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
          await dostepnosc(page);
        }
      }
    });
  }

  test('telefon: menu wysuwa się, trzyma fokus, Esc i wybór pozycji je zamykają', async ({
    page,
  }) => {
    await page.setViewportSize({ width: 390, height: 800 });
    await zaloguj(page);
    const panel = page.getByRole('navigation', { name: 'Menu główne' });
    await expect(panel).toBeHidden();
    await page.getByRole('button', { name: 'Menu', exact: true }).click();
    await expect(panel).toBeVisible();
    await dostepnosc(page);
    await expect(page.locator('#panel :focus')).toHaveCount(1);
    await page.keyboard.press('Escape');
    await expect(panel).toBeHidden();
    await expect(page.getByRole('button', { name: 'Menu', exact: true })).toBeFocused();

    await page.getByRole('button', { name: 'Menu', exact: true }).click();
    await page.getByRole('searchbox', { name: 'Szukaj w menu' }).fill('kontrah');
    await panel.getByRole('link', { name: 'Kontrahenci' }).click();
    await expect(page).toHaveURL(/\/kontrahenci$/);
    await expect(panel).toBeHidden();
  });
});
