import { expect, test } from '@playwright/test';
import { dostepnosc, syntetycznyNip, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('kontrahenci: pole własne, CRUD, załączniki', () => {
  wymagajStacku();
  test.describe.configure({ mode: 'serial' });

  const u = unikat();
  const klucz = `sprawa_${u.replace(/[^a-z0-9]/g, '')}`.slice(0, 30);
  const etykieta = `Numer sprawy ${u}`;
  const nazwa = `E2E Kontrahent ${u}`;
  let nip = '';

  test.beforeEach(async ({ page }) => {
    await zaloguj(page);
  });

  test('definicja pola własnego (bez migracji i zmiany kodu)', async ({ page }) => {
    await page.goto('/ustawienia/pola-wlasne');
    await expect(page).toHaveTitle('Pola własne — MojeKPiR');
    await page.getByLabel('Encja').click();
    await page.getByRole('option', { name: 'Kontrahent', exact: true }).click();
    await page.getByRole('button', { name: 'Nowe pole' }).click();

    // Walidacja: pusty klucz i etykieta nie przechodzą.
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await expect(page.getByText('Podaj etykietę.')).toBeVisible();

    await page.getByLabel('Klucz', { exact: true }).fill(klucz);
    await page.getByLabel('Etykieta', { exact: true }).fill(etykieta);
    await page.getByLabel('Typ pola').click();
    await page.getByRole('option', { name: 'Tekst', exact: true }).click();
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await expect(page.getByRole('row', { name: new RegExp(etykieta) })).toBeVisible();
    await dostepnosc(page);
  });

  test('tworzenie kontrahenta z wartością pola własnego, lista, edycja', async ({ page }) => {
    nip = syntetycznyNip();
    await page.goto('/kontrahenci/nowy');
    await expect(page).toHaveTitle('Nowy kontrahent — MojeKPiR');

    // Walidacja po stronie klienta: pola wymagane.
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await expect(page.getByText('Pole wymagane.').first()).toBeVisible();

    await page.getByLabel('Rodzaj kontrahenta').click();
    await page.getByRole('option', { name: 'Firma' }).click();
    await page.getByLabel('Nazwa', { exact: true }).fill(nazwa);
    await page.getByLabel('Rodzaj identyfikatora').click();
    await page.getByRole('option', { name: 'NIP' }).click();

    // Błąd z serwera (ProblemDetails) wraca przy polu: NIP z błędną sumą kontrolną.
    await page.getByLabel('Identyfikator', { exact: true }).fill('1234567890');
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await expect(
      page
        .getByRole('main')
        .getByText(/NIP|identyfikator|suma kontrolna/i)
        .filter({ hasNotText: 'Rodzaj' })
        .first(),
    ).toBeVisible();
    await expect(page).toHaveURL(/\/kontrahenci\/nowy$/);

    await page.getByLabel('Identyfikator', { exact: true }).fill(nip);
    await page.getByLabel('Ulica').fill('Testowa');
    await page.getByLabel('Numer budynku').fill('1');
    await page.getByLabel('Kod pocztowy').fill('00-001');
    await page.getByLabel('Miejscowość').fill('Warszawa');
    await page.getByLabel(etykieta).fill('SPR/2026/1');

    // Reguła domenowa z serwera (ProblemDetails) pokazana użytkownikowi: wymagany Dostawca lub Odbiorca.
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await expect(page.getByText('Kontrahent musi być dostawcą lub odbiorcą')).toBeVisible();
    await page.getByRole('checkbox', { name: 'Dostawca' }).check();
    await page.getByRole('button', { name: 'Zapisz' }).click();

    await expect(page).toHaveURL(/\/kontrahenci(\/[0-9a-f-]{36})?$/);
    await page.goto('/kontrahenci');
    await page.getByLabel(/Szukaj/).fill(u);
    await page.getByRole('button', { name: 'Filtruj' }).click();
    const link = page.getByRole('link', { name: nazwa });
    await expect(link).toBeVisible();
    await link.click();

    await expect(page.getByLabel(etykieta)).toHaveValue('SPR/2026/1');
    await page.getByLabel(etykieta).fill('SPR/2026/2');
    await page.getByLabel('Miejscowość').fill('Kraków');
    const zapisano = page.waitForResponse(
      (r) => r.request().method() === 'PUT' && r.url().includes('/kontrahenci/') && r.ok(),
    );
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await zapisano;
    await page.reload();
    await expect(page.getByLabel(etykieta)).toHaveValue('SPR/2026/2');
    await expect(page.getByLabel('Miejscowość')).toHaveValue('Kraków');
    await dostepnosc(page);
  });

  test('załącznik: wysłanie, pobranie (ta sama treść), usunięcie z potwierdzeniem', async ({
    page,
  }) => {
    await page.goto('/kontrahenci');
    await page.getByLabel(/Szukaj/).fill(u);
    await page.getByRole('button', { name: 'Filtruj' }).click();
    await page.getByRole('link', { name: nazwa }).click();

    const tresc = `Treść załącznika e2e ${u}\n`;
    await page
      .locator('input[type=file]')
      .first()
      .setInputFiles({
        name: `notatka-${u}.txt`,
        mimeType: 'text/plain',
        buffer: Buffer.from(tresc),
      });
    const pozycja = page.getByRole('listitem').filter({ hasText: `notatka-${u}.txt` });
    await expect(pozycja).toBeVisible();

    const [pobranie] = await Promise.all([
      page.waitForEvent('download'),
      pozycja.getByRole('button', { name: 'Pobierz', exact: true }).click(),
    ]);
    const { readFile } = await import('node:fs/promises');
    expect(await readFile((await pobranie.path()) ?? '', 'utf8')).toBe(tresc);

    // Usunięcie wymaga potwierdzenia; anulowanie nic nie zmienia.
    await pozycja.getByRole('button', { name: 'Usuń' }).click();
    await page.getByRole('button', { name: 'Anuluj' }).click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(pozycja.getByRole('button', { name: 'Pobierz', exact: true })).toBeVisible();
    await pozycja.getByRole('button', { name: 'Usuń' }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    await expect(pozycja).toHaveCount(0);
    await page.getByRole('checkbox', { name: 'Pokaż usunięte' }).check();
    await expect(pozycja.getByRole('button', { name: 'Przywróć' })).toBeVisible();
  });

  test('archiwizacja kontrahenta znika z domyślnej listy', async ({ page }) => {
    await page.goto('/kontrahenci');
    await page.getByLabel(/Szukaj/).fill(u);
    await page.getByRole('button', { name: 'Filtruj' }).click();
    await page.getByRole('link', { name: nazwa }).click();
    await page.getByRole('button', { name: 'Archiwizuj' }).click();
    const potwierdz = page.getByRole('button', { name: 'Potwierdź' });
    if (await potwierdz.isVisible().catch(() => false)) {
      await potwierdz.click();
    }
    await page.goto('/kontrahenci');
    await page.getByLabel(/Szukaj/).fill(u);
    await page.getByRole('button', { name: 'Filtruj' }).click();
    await expect(page.getByRole('link', { name: nazwa })).toHaveCount(0);
  });
});
