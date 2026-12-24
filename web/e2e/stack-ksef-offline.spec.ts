import { expect, test } from '@playwright/test';
import { dostepnosc, wymagajStacku, zaloguj } from './support/stack';

test.describe('faktury offline KSeF', () => {
  wymagajStacku();

  test('ekran wyjaśnia zlecenie przesłania, brak certyfikatu i formularz komunikatu', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.goto('/ksef/offline');
    await expect(page).toHaveTitle('Faktury offline — MojeKPiR');
    await expect(page.getByRole('heading', { level: 1, name: 'Faktury offline' })).toBeVisible();
    await expect(page.getByText('Wystawienie offline to zlecenie przesłania')).toBeVisible();
    await expect(page.getByText('Firma nie ma certyfikatu KSeF typu Offline')).toBeVisible();
    await expect(page.getByText('Brak zapisanych komunikatów.')).toBeVisible();
    await dostepnosc(page);

    await page.getByRole('button', { name: 'Zapisz komunikat ministerstwa' }).click();
    await expect(page.getByLabel('Rodzaj', { exact: false }).first()).toBeVisible();
    await dostepnosc(page);
  });
});
