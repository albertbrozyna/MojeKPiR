import { expect, test } from '@playwright/test';
import { bezPrzepelnienia, dostepnosc, wymagajStacku, zaloguj } from './support/stack';

test.describe('pulpit', () => {
  wymagajStacku();

  test('karty można ukryć i przestawić klawiaturą, a układ zostaje po odświeżeniu', async ({
    page,
  }) => {
    await zaloguj(page);
    const karty = page.locator('[data-karta]');
    await expect(karty.first()).toHaveAttribute('data-karta', 'terminy');
    await dostepnosc(page);

    await page.getByRole('button', { name: 'Dostosuj widok' }).click();
    const edytor = page.getByRole('region', { name: 'Edytor układu' });
    const element = (klucz: string) => edytor.locator(`[data-klucz="${klucz}"]`);
    await element('terminy').focus();
    await page.keyboard.press('Delete');
    await expect(edytor.getByRole('button', { name: '+ Najbliższe terminy' })).toBeVisible();
    await element('zobowiazania').focus();
    await page.keyboard.press('Space');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('Space');
    await dostepnosc(page);
    await edytor.getByRole('button', { name: 'Zapisz układ' }).click();
    await expect(karty.first()).toHaveAttribute('data-karta', 'zobowiazania');
    await expect(page.locator('[data-karta="terminy"]')).toHaveCount(0);

    await page.reload();
    await expect(karty.first()).toHaveAttribute('data-karta', 'zobowiazania');

    await page.getByRole('button', { name: 'Dostosuj widok' }).click();
    await edytor.getByRole('button', { name: 'Przywróć domyślny' }).click();
    await expect(karty.first()).toHaveAttribute('data-karta', 'terminy');
  });

  test('telefon: karty mieszczą się na ekranie', async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 800 });
    await zaloguj(page);
    await expect(page.locator('[data-karta]').first()).toBeVisible();
    await bezPrzepelnienia(page);
    await dostepnosc(page);
  });
});
