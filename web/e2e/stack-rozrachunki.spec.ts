import { expect, test } from '@playwright/test';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('rozrachunki: stan otwarcia, płatność, anulowanie', () => {
  wymagajStacku();

  test('rejestruje zapłatę rozrachunku i ją anuluje', async ({ page }) => {
    const numer = `BO/${unikat()}`;
    await zaloguj(page);
    await page.goto('/rozrachunki/nowy');
    await page.getByLabel('Numer', { exact: true }).fill(numer);
    await page.getByLabel('Nazwa (bez kontrahenta w kartotece)').fill('Klient próbny');
    await page.getByLabel('Data dokumentu').fill('2026-01-10');
    await page.getByLabel('Termin płatności').fill('2026-01-24');
    await page.getByLabel('Kwota', { exact: true }).fill('250.50');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText(numer);
    await expect(page.getByText('do zapłaty')).toBeVisible();
    await dostepnosc(page);

    await page.getByRole('button', { name: 'Zarejestruj płatność' }).click();
    await expect(page.getByLabel('Kwota', { exact: true })).toHaveValue('250.50');
    await dostepnosc(page);
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await expect(page.getByText('Płatność zapisana.')).toBeVisible();
    await expect(page.getByText(/^\s*zapłacony\s*$/)).toBeVisible();

    await page.getByRole('main').getByRole('listitem').getByRole('link').click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Płatność');
    await dostepnosc(page);
    await page.getByLabel('Powód anulowania').fill('pomyłka');
    await page.getByRole('button', { name: 'Anuluj płatność' }).click();
    await expect(page.getByText('Płatność anulowana. Powód: pomyłka')).toBeVisible();

    await page.goto('/rozrachunki');
    await expect(page.getByRole('row', { name: new RegExp(numer) })).toBeVisible();
    await dostepnosc(page);
  });
});
