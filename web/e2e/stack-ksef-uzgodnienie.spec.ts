import { expect, test } from '@playwright/test';
import { dostepnosc, wymagajStacku, zaloguj } from './support/stack';

test.describe('uzgodnienie z KSeF', () => {
  wymagajStacku();

  test('ekran pokazuje podsumowanie, brak danych z KSeF i ustawienia listy sprzedaży', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.goto('/ksef/uzgodnienie/miesiac/2026-12');
    await expect(page).toHaveTitle('Uzgodnienie z KSeF — MojeKPiR');
    await expect(page.getByRole('heading', { level: 1, name: 'Uzgodnienie z KSeF' })).toBeVisible();
    await expect(page.getByLabel('Od dnia')).toHaveValue('2026-12-01');
    await expect(page.getByText('Nie pobrano jeszcze listy sprzedaży z KSeF')).toBeVisible();
    await expect(page.getByRole('heading', { level: 2, name: 'Różnice' })).toBeVisible();
    await dostepnosc(page);

    await page.getByRole('button', { name: 'Następny miesiąc' }).click();
    await expect(page.getByLabel('Od dnia')).toHaveValue('2027-01-01');
  });

  test('nieistniejąca różnica daje czytelny komunikat, także po odświeżeniu adresu', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.goto('/ksef/uzgodnienie/zakup_kwota~k-00000000000000000000000000000001');
    await expect(page.getByRole('alert')).toContainText('Tej różnicy już nie ma');
    await expect(page.getByRole('link', { name: 'Wróć do uzgodnienia' })).toBeVisible();
    await dostepnosc(page);
  });
});
