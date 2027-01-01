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

  test('wybór zostaje na koncie, a paleta firmy obowiązuje bez własnego wyboru', async ({
    page,
  }) => {
    await zaloguj(page);
    const html = page.locator('html');
    const wybierz = async (rola: 'menuitemradio' | 'menuitem', nazwa: string, adres: RegExp) => {
      await page.getByRole('button', { name: 'Wygląd' }).click();
      const zapis = page.waitForResponse(
        (r) => adres.test(r.url()) && r.request().method() === 'PUT',
      );
      await page.getByRole(rola, { name: nazwa }).click();
      expect((await zapis).status()).toBe(204);
      await expect(page.getByRole('menu')).toHaveCount(0);
    };
    const nowaPrzegladarka = async () => {
      await page.evaluate(() => localStorage.clear());
      await page.reload();
    };

    await wybierz('menuitemradio', 'Ciemny', /wyglad$/);
    await wybierz('menuitemradio', 'Granat', /wyglad$/);
    await nowaPrzegladarka();
    await expect(html).toHaveAttribute('data-paleta', 'granat');
    await expect(html).toHaveAttribute('data-tryb', 'ciemny');

    await wybierz('menuitem', 'Ustaw tę paletę jako domyślną firmy', /wyglad\/firma$/);
    await expect(page.getByText('Zapisano paletę firmy.')).toBeAttached();
    await dostepnosc(page);
    await wybierz('menuitemradio', 'Miedź', /wyglad$/);
    await wybierz('menuitemradio', 'Jak w firmie', /wyglad$/);
    await nowaPrzegladarka();
    await expect(html).toHaveAttribute('data-paleta', 'granat');

    await wybierz('menuitem', 'Usuń domyślną paletę firmy', /wyglad\/firma$/);
  });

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
