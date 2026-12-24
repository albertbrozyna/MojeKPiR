import { expect, test } from '@playwright/test';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('faktura od szkicu do zapłaty z wyciągu', () => {
  wymagajStacku();

  test('wystawia fakturę, a wpływ z wyciągu rozlicza ją po przyjęciu propozycji', async ({
    page,
  }) => {
    const u = unikat();
    // Kwota inna w każdym przebiegu, żeby wskazywała tylko tę fakturę.
    const netto = 1000 + (Date.now() % 8000);
    const brutto = ((netto * 123) / 100).toFixed(2);
    await zaloguj(page);

    await page.goto('/faktury/nowa');
    await page.getByLabel('Nabywca (kontrahent)').fill('Beta');
    await page.getByRole('option', { name: /Beta Wzór/ }).click();
    if ((await page.getByLabel('Nazwa towaru lub usługi').count()) === 0) {
      await page.getByRole('button', { name: 'Dodaj pozycję' }).click();
    }
    await page.getByLabel('Nazwa towaru lub usługi').fill(`Usługa ${u}`);
    await page.getByLabel('Ilość').fill('1');
    await page.getByLabel('Cena jednostkowa').fill(String(netto));
    await page.getByLabel('Stawka VAT').click();
    await page.getByRole('option', { name: '23%' }).click();
    await page.getByRole('button', { name: 'Zapisz szkic' }).click();
    await expect(page).toHaveURL(/\/faktury\/[0-9a-f-]{36}$/);
    await expect(page.getByRole('table', { name: 'Podsumowanie stawek' })).toContainText(
      brutto.slice(-2),
    );

    await page.getByRole('button', { name: 'Wystaw', exact: true }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    const naglowek = page.getByRole('heading', { level: 1 });
    await expect(naglowek).toContainText('Wystawiona');
    const numer = /FV\/\d+\/\d{4}/.exec(await naglowek.innerText())?.[0] ?? '';
    expect(numer).not.toBe('');
    await dostepnosc(page);
    const adresFaktury = page.url();

    // Wyciąg z jednym wpływem za tę fakturę.
    const profil = `Zapłaty ${u}`;
    await page.goto('/wyciagi');
    await page.getByLabel('Nazwa profilu').fill(profil);
    await page.getByLabel('Data księgowania', { exact: true }).fill('Data');
    await page.getByLabel('Kwota (ze znakiem)').fill('Kwota');
    await page.getByLabel('Kontrahent', { exact: true }).fill('Kontrahent');
    await page.getByLabel('Kolumny tytułu (po przecinku)').fill('Tytul');
    await page.getByRole('button', { name: 'Zapisz profil' }).click();
    await expect(page.getByLabel('Profil CSV')).toBeVisible();
    await page.getByTestId('rachunek').selectOption({ index: 1 });
    await page
      .getByLabel('Format pliku')
      .selectOption({ label: 'CSV z profilem mapowania kolumn' });
    await page.getByLabel('Profil CSV').selectOption({ label: profil });
    const dzis = new Date().toISOString().slice(0, 10);
    const csv = `Data;Kwota;Kontrahent;Tytul\n${dzis};${brutto.replace('.', ',')};Beta Wzór Sp. z o.o.;Zapłata ${numer} ${u}\n`;
    await page
      .locator('input[type=file]')
      .setInputFiles({ name: `${u}.csv`, mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await page.getByRole('button', { name: 'Podgląd' }).click();
    await page.getByTestId('zatwierdz').click();
    await expect(page.getByText(/Zaimportowano 1 transakcji/)).toBeVisible();

    await page.goto('/wyciagi/parowanie');
    const przelew = page.getByRole('row').filter({ hasText: u });
    await expect(przelew).toBeVisible();
    await dostepnosc(page);
    await przelew.getByRole('link').click();
    const propozycje = page.getByRole('region', { name: 'Propozycje' });
    await expect(propozycje).toContainText(numer);
    await dostepnosc(page);
    await page.screenshot({ path: test.info().outputPath('propozycje.png'), fullPage: true });
    await propozycje.getByRole('button').first().click();
    await expect(page.getByRole('region', { name: 'Dopasowanie', exact: true })).toBeVisible();
    await dostepnosc(page);

    await page.goto(adresFaktury);
    await expect(page.getByText('Zapłata: zapłacony')).toBeVisible();
    await page.screenshot({ path: test.info().outputPath('faktura.png'), fullPage: true });

    await page.goto('/wyciagi/parowanie/ustawienia');
    await expect(page.getByRole('heading', { name: 'Ustawienia dopasowania' })).toBeVisible();
    await dostepnosc(page);
  });
});
