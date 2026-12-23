import { expect, test } from '@playwright/test';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('windykacja: wezwanie do zapłaty', () => {
  wymagajStacku();

  test('przelicza i wystawia wezwanie, a potem je anuluje', async ({ page }) => {
    const numer = `BO/${unikat()}`;
    await zaloguj(page);
    // Wierzyciel na piśmie to dane firmy; firma demo nie ma adresu.
    await page.goto('/firma');
    const siedziba = page.getByRole('group', { name: 'Adres siedziby' });
    await siedziba.getByLabel('Ulica').fill('Prosta');
    await siedziba.getByLabel('Numer budynku').fill('1');
    await siedziba.getByLabel('Kod pocztowy').fill('00-001');
    await siedziba.getByLabel('Miejscowość').fill('Warszawa');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).first().click();
    await expect(page.getByText('Zapisano.')).toBeVisible();
    // Pismo potrzebuje jednej serii numeracji typu WZ; przy ponownym uruchomieniu już istnieje.
    await page.goto('/ustawienia/numeracja');
    await expect(page.getByRole('listitem').first()).toBeVisible();
    if ((await page.getByText('Wezwania e2e').count()) === 0) {
      await page.getByLabel('Kod', { exact: true }).fill('WZ');
      await page.getByLabel('Nazwa', { exact: true }).fill('Wezwania e2e');
      await page.getByLabel('Typy dokumentów (po przecinku)').fill('WZ');
      await page.getByLabel('Wzorzec', { exact: true }).fill('WZ/{NR}/{RRRR}');
      await page.getByRole('button', { name: 'Utwórz serię' }).click();
      await expect(page.getByText('Wezwania e2e')).toBeVisible();
    }
    await page.goto('/rozrachunki/nowy');
    await page.getByLabel('Numer', { exact: true }).fill(numer);
    await page.getByLabel('Nazwa (bez kontrahenta w kartotece)').fill('Dłużnik próbny');
    await page.getByLabel('Data dokumentu').fill('2026-01-10');
    await page.getByLabel('Termin płatności').fill('2026-01-23');
    await page.getByLabel('Kwota', { exact: true }).fill('1000');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await page.getByRole('link', { name: 'Wezwanie lub nota odsetkowa' }).click();
    await expect(page.getByRole('checkbox', { name: new RegExp(numer) })).toBeChecked();
    await dostepnosc(page);

    await page.getByRole('button', { name: 'Przelicz' }).click();
    await expect(page.getByRole('heading', { name: 'Wyliczenie' })).toBeVisible();
    await expect(page.getByText('2026-01-24 – 2026-03-04')).toBeVisible();
    await page.getByRole('button', { name: 'Wystaw' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Pismo');
    await dostepnosc(page);

    const pobieranie = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Pobierz PDF' }).click();
    expect((await pobieranie).suggestedFilename()).toMatch(/\.pdf$/);

    await page.getByLabel('Powód anulowania').fill('pomyłka');
    await page.getByRole('button', { name: 'Anuluj pismo' }).click();
    await expect(page.getByText('Pismo anulowane. Powód: pomyłka')).toBeVisible();
    await page.goto('/windykacja');
    await expect(page.getByRole('row', { name: /Dłużnik próbny/ }).first()).toBeVisible();
    await dostepnosc(page);
  });
});
