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

    // Umowa leasingu: harmonogram, a z raty — nowy zakup z gotowym podziałem na kapitał i odsetki.
    await page.getByRole('button', { name: 'Umowa leasingu', exact: true }).click();
    await page.getByLabel('Numer umowy').fill('L/7/2026');
    await page.getByLabel('Firma leasingowa').fill('Leasing SA');
    await page.getByLabel('Dzień odbioru i opłaty wstępnej').fill('2026-10-05');
    await page.getByLabel('Wartość samochodu netto').fill('180000');
    await page.getByLabel('Opłata wstępna netto').fill('18000');
    await page.getByLabel('Rata miesięczna netto').fill('4000');
    await page.getByLabel('Liczba rat').fill('36');
    await page.getByLabel('Termin pierwszej raty').fill('2026-11-10');
    await page.getByLabel('Wykup netto').fill('36000');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await page.getByText('Harmonogram opłat', { exact: true }).click();
    const harmonogram = page.getByRole('region', { name: 'Harmonogram opłat leasingowych' });
    await expect(harmonogram.getByRole('row')).toHaveCount(39);
    await dostepnosc(page);
    await page.screenshot({ path: test.info().outputPath('leasing.png') });

    await page.getByRole('button', { name: 'Wpisz fakturę: rata 1 z 36' }).click();
    await expect(page).toHaveURL(/\/zakupy\/nowy$/);
    await expect(page.getByLabel('Termin płatności')).toHaveValue('2026-11-10');
    const kwoty = page.getByLabel('Netto', { exact: true });
    await expect(kwoty).toHaveCount(2);
    const netto = await Promise.all([kwoty.nth(0).inputValue(), kwoty.nth(1).inputValue()]);
    expect(netto.reduce((suma, k) => suma + Number(k.replace(',', '.')), 0)).toBeCloseTo(4000, 2);
    await page.screenshot({ path: test.info().outputPath('faktura-za-rate.png'), fullPage: true });
  });
});
