import { expect, test } from '@playwright/test';
import { dostepnosc, syntetycznyIban, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('wyciągi bankowe: profil CSV i podgląd importu', () => {
  wymagajStacku();

  test('rachunek firmy → profil CSV → podgląd syntetycznego pliku (bez zapisu)', async ({
    page,
  }) => {
    const u = unikat();
    const iban = syntetycznyIban();
    const profil = `Profil E2E ${u}`;
    await zaloguj(page);

    // Rachunek bankowy firmy (źródło dla importu).
    await page.goto('/firma');
    await page.getByLabel('IBAN').fill(iban);
    await page.getByLabel('Nazwa banku').fill('Bank Testowy');
    await page.getByRole('button', { name: 'Dodaj rachunek' }).click();
    const rachunek = page.getByRole('listitem').filter({ hasText: iban.slice(-8) });
    await expect(rachunek).toBeVisible();

    await page.goto('/wyciagi');
    await expect(page).toHaveTitle('Wyciągi bankowe — MojeKPiR');
    await dostepnosc(page);

    // Profil mapowania kolumn CSV.
    await page.getByLabel('Nazwa profilu').fill(profil);
    await page.getByLabel('Data księgowania', { exact: true }).fill('Data');
    await page.getByLabel('Kwota (ze znakiem)').fill('Kwota');
    await page.getByLabel('Kontrahent', { exact: true }).fill('Kontrahent');
    await page.getByLabel('Kolumny tytułu (po przecinku)').fill('Tytul');
    await page.getByRole('button', { name: 'Zapisz profil' }).click();
    await expect(page.getByLabel('Profil CSV')).toBeVisible();

    // Natywne <select>: IBAN w liście jest zamaskowany (ostatnie 4 cyfry).
    await page.getByTestId('rachunek').selectOption({ label: `PL**\u2026${iban.slice(-4)} (PLN)` });
    await page
      .getByLabel('Format pliku')
      .selectOption({ label: 'CSV z profilem mapowania kolumn' });
    await page.getByLabel('Profil CSV').selectOption({ label: profil });

    const csv =
      'Data;Kwota;Kontrahent;Tytul\n2026-12-01;-123,45;Sklep Testowy;Zakup materiałów\n2026-12-02;2500,00;Klient Testowy;Faktura FV/1/2026\n';
    await page
      .locator('input[type=file]')
      .setInputFiles({ name: 'wyciag.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await page.getByRole('button', { name: 'Podgląd' }).click();

    const podglad = page.getByRole('region', { name: 'Podgląd transakcji' });
    await expect(podglad).toBeVisible();
    await expect(podglad.getByRole('row')).toHaveCount(3); // nagłówek + 2 transakcje
    await expect(podglad).toContainText('01.12.2026');
    await expect(podglad).toContainText(/-123,45/);
    await expect(podglad).toContainText('Sklep Testowy');
    await dostepnosc(page);

    // Sprzątanie: usunięcie rachunku (z potwierdzeniem).
    await page.goto('/firma');
    await rachunek.getByRole('button', { name: 'Usuń' }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    await expect(rachunek).toHaveCount(0);
  });
});
