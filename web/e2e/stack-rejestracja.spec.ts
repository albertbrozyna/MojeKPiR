import { expect, test } from '@playwright/test';
import { dostepnosc, linkZMaila, syntetycznyNip, unikat, wymagajStacku } from './support/stack';

test.describe('rejestracja → potwierdzenie e-mail → logowanie → firma', () => {
  wymagajStacku();

  test('pełna ścieżka nowego użytkownika', async ({ page, request }) => {
    const email = `e2e-${unikat()}@example.test`;
    const haslo = `Haslo-${unikat()}-Zx9!`;
    const nazwaFirmy = `Firma E2E ${unikat()}`;

    await page.goto('/rejestracja');
    await expect(page).toHaveTitle('Rejestracja — MojeKPiR');
    await dostepnosc(page);

    // Walidacja po stronie klienta (za krótkie hasło) nie wysyła żądania.
    await page.getByLabel('E-mail').fill(email);
    await page.getByLabel('Hasło').fill('krotkie');
    await page.getByRole('button', { name: 'Zarejestruj' }).click();
    await expect(page.getByRole('alert')).toContainText('min. 12 znaków');

    await page.getByLabel('Hasło').fill(haslo);
    await page.getByRole('button', { name: 'Zarejestruj' }).click();
    await expect(page.getByRole('main').getByRole('status')).toContainText(
      'wysłaliśmy na niego wiadomość',
    );

    // Logowanie przed potwierdzeniem adresu jest odrzucane.
    await page.goto('/logowanie');
    await page.getByLabel('E-mail').fill(email);
    await page.getByLabel('Hasło').fill(haslo);
    await page.getByRole('button', { name: 'Zaloguj' }).click();
    await expect(page.getByRole('alert')).toBeVisible();

    const link = await linkZMaila(request, email, 'potwierdz-email');
    await page.goto(link);
    await expect(page.getByRole('main').getByRole('status')).toContainText(
      'Adres e-mail potwierdzony',
    );

    await page.goto('/logowanie');
    await page.getByLabel('E-mail').fill(email);
    await page.getByLabel('Hasło').fill(haslo);
    await page.getByRole('button', { name: 'Zaloguj' }).click();
    await expect(page.getByRole('heading', { name: 'Witaj w MojeKPiR' })).toBeVisible();

    // Nowy użytkownik nie ma firmy: tworzy ją (NIP z poprawną sumą kontrolną).
    await page.goto('/firma/nowa');
    await expect(page).toHaveTitle('Nowa firma — MojeKPiR');
    await page.getByLabel('Nazwa firmy').fill(nazwaFirmy);
    await page.getByRole('button', { name: 'Utwórz firmę' }).click();
    await expect(
      page.getByRole('button', { name: new RegExp(`Firma: ${nazwaFirmy}`) }),
    ).toBeVisible();
    await expect(page.getByRole('main').getByRole('link', { name: 'Kontrahenci' })).toBeVisible();

    // Profil firmy: walidacja sumy kontrolnej NIP (komunikat przy polu), potem zapis i odczyt po przeładowaniu.
    await page.goto('/firma');
    await expect(page).toHaveTitle('Firma — MojeKPiR');
    await expect(page.getByRole('heading', { name: 'Dane firmy', level: 1 })).toBeVisible();
    await dostepnosc(page);
    const nip = page.getByLabel('NIP', { exact: true });
    await nip.fill('1234567890');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).first().click();
    await expect(page.getByText('Niepoprawny NIP')).toBeVisible();
    const poprawny = syntetycznyNip();
    await nip.fill(poprawny);
    await page.getByRole('button', { name: 'Zapisz', exact: true }).first().click();
    await expect(page.getByText('Zapisano.')).toBeVisible();
    await page.reload();
    await expect(page.getByLabel('NIP', { exact: true })).toHaveValue(poprawny);
  });
});
