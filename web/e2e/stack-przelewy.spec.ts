import { expect, test } from '@playwright/test';
import { dostepnosc, wymagajStacku, zaloguj } from './support/stack';

test.describe('przelewy: lista, formularz paczki i ustawienia', () => {
  wymagajStacku();

  test('ekrany są dostępne, a paczki bez przelewów nie da się zapisać', async ({ page }) => {
    await zaloguj(page);
    await page.goto('/przelewy');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Przelewy');
    await dostepnosc(page);

    await page.getByRole('link', { name: 'Przygotuj przelewy' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Nowa paczka przelewów');
    await expect(page.getByLabel('Nazwa paczki')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Zapisz paczkę' })).toBeDisabled();
    await page.getByRole('button', { name: 'Dodaj podatek lub składki ZUS' }).click();
    await expect(page.getByRole('button', { name: 'Zatwierdź przelew' })).toBeVisible();
    await dostepnosc(page);

    await page.goto('/przelewy/ustawienia');
    await expect(page.getByLabel('Błędy sprawdzenia blokują utworzenie pliku')).toBeVisible();
    await dostepnosc(page);
  });
});
