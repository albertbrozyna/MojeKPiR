import { expect, test } from '@playwright/test';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('pojazdy: karta i zasady rozliczania', () => {
  wymagajStacku();

  test('dodaje samochód w leasingu i pokazuje, jak rozlicza się wydatki', async ({ page }) => {
    const numer = `E2E${unikat().slice(-5).toUpperCase()}`;
    await zaloguj(page);
    await page.goto('/pojazdy');
    await expect(page.getByRole('heading', { name: 'Pojazdy', level: 1 })).toBeVisible();
    await dostepnosc(page);

    await page.getByRole('link', { name: 'Dodaj pojazd' }).click();
    await page.getByLabel('Numer rejestracyjny').fill(numer);
    await page.getByLabel('Marka').fill('Skoda');
    await page.getByLabel('Model').fill('Octavia');
    await page.getByLabel('Używany w działalności od').fill('2026-06-01');
    await page.getByLabel('Rodzaj pojazdu').click();
    await page.getByRole('option', { name: 'Samochód osobowy' }).click();
    await page.getByLabel('Podstawa używania').click();
    await page.getByRole('option', { name: /leasing/i }).click();
    await page.getByLabel('Napęd').click();
    await page.getByRole('option').last().click();
    await page.getByLabel(/^Wartość samochodu/).fill('200000');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();

    // Bez wskazanego sposobu: użytek mieszany — 50% VAT, 75% kosztu, rata w proporcji limitu do wartości.
    await expect(page).toHaveURL(/\/pojazdy\/[0-9a-f-]{36}$/);
    const zasady = page.getByRole('region', { name: 'Zasady rozliczania wydatków' });
    await expect(zasady).toContainText('75%');
    await expect(zasady).toContainText(/100\s000,00.* \/ 200\s000,00/);
    await dostepnosc(page);
    await page.screenshot({ path: test.info().outputPath('pojazd.png'), fullPage: true });
  });
});
