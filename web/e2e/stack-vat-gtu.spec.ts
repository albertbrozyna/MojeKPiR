import { expect, test } from '@playwright/test';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('kod GTU z katalogu w ewidencji VAT', () => {
  wymagajStacku();

  test('trafia na zapis po wystawieniu faktury, a ekran oznaczeń zmienia go na wielu zapisach', async ({
    page,
  }) => {
    const u = unikat();
    await zaloguj(page);

    await page.goto('/katalog/nowy');
    await page.getByLabel('Kod (SKU)').fill(u);
    await page.getByLabel('Nazwa', { exact: true }).fill(`Doradztwo ${u}`);
    await page.getByLabel('Rodzaj').click();
    await page.getByRole('option', { name: 'Usługa' }).click();
    await page.getByLabel('Jednostka').click();
    await page.getByRole('option', { name: /^godzina/ }).click();
    await page.getByLabel('Cena netto').fill('150');
    await page.getByLabel('Stawka VAT').click();
    await page.getByRole('option', { name: '23' }).first().click();
    await page.getByLabel('Kod GTU do JPK_V7').click();
    await page.getByRole('option', { name: /^GTU_12/ }).click();
    await page.screenshot({ path: test.info().outputPath('katalog.png'), fullPage: true });
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await expect(page).toHaveURL(/\/katalog\/[0-9a-f-]{36}$/);

    await page.goto('/faktury/nowa');
    await page.getByLabel('Nabywca (kontrahent)').fill('Beta');
    await page.getByRole('option', { name: /Beta Wzór/ }).click();
    const pozycja = page.getByRole('region', { name: 'Pozycja 1' });
    await pozycja.getByRole('combobox', { name: 'Wybierz z katalogu' }).fill(u);
    await page.getByRole('option', { name: new RegExp(u) }).click();
    await page.getByLabel('Ilość').fill('1');
    await page.getByRole('button', { name: 'Zapisz szkic' }).click();
    await expect(page).toHaveURL(/\/faktury\/[0-9a-f-]{36}$/);
    await page.getByRole('button', { name: 'Wystaw', exact: true }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    const naglowek = page.getByRole('heading', { level: 1 });
    await expect(naglowek).toContainText('Wystawiona');
    const numer = /FV\/\d+\/\d{4}/.exec(await naglowek.innerText())?.[0] ?? '';

    // Zapis ewidencji powstaje w tle, chwilę po wystawieniu.
    const wiersz = page.getByRole('row').filter({ hasText: numer });
    await expect(async () => {
      await page.goto('/vat/oznaczenia');
      await expect(wiersz).toContainText('GTU_12', { timeout: 2000 });
    }).toPass({ timeout: 30_000 });

    await wiersz.getByRole('checkbox').check();
    await page.getByLabel('Kod', { exact: true }).click();
    await page.getByRole('option', { name: /^GTU_12/ }).click();
    await page.screenshot({ path: test.info().outputPath('oznaczenia.png'), fullPage: true });
    await dostepnosc(page);
    await page.getByRole('button', { name: 'Usuń kod z zaznaczonych' }).click();
    await expect(page.getByText('Zmieniono zapisów: 1.')).toBeVisible();
    await expect(wiersz).not.toContainText('GTU_12');
  });
});
