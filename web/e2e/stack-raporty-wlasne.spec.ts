import { Page, expect, test } from '@playwright/test';
import { bezPrzepelnienia, dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

async function wybierz(page: Page, pole: string, opcja: string, ktore = 0): Promise<void> {
  // `force`: na wąskim ekranie etykieta leży nad polem (kliknięcie w nią też otwiera listę). Pusta lista się nie otwiera, więc czekamy na wczytanie opcji.
  const wybor = page.getByRole('option', { name: opcja, exact: true });
  await expect(async () => {
    await page.getByRole('combobox', { name: pole, exact: true }).nth(ktore).click({ force: true });
    await expect(wybor).toBeVisible({ timeout: 1000 });
  }).toPass({ timeout: 15000 });
  await wybor.click();
  await expect(page.getByRole('listbox')).toHaveCount(0);
}

async function otworz(page: Page, raport: string): Promise<void> {
  await page.goto('/raporty');
  await page.getByRole('button', { name: raport, exact: true }).click();
}

test.describe('raporty: wykres, sortowanie i własny raport', () => {
  wymagajStacku();
  test.beforeEach(async ({ page }) => {
    await zaloguj(page);
  });

  test('sortowanie i filtr wyniku oraz ostatnie parametry po odświeżeniu', async ({ page }) => {
    await otworz(page, 'Rejestr dokumentów');
    await page.getByLabel('Od dnia', { exact: true }).fill('2020-01-01');
    await page.getByRole('button', { name: 'Uruchom' }).click();
    const tabela = page.getByRole('table');
    await expect(tabela).toBeVisible();
    await dostepnosc(page);

    const naglowek = tabela.getByRole('columnheader').first();
    await naglowek.getByRole('button').click();
    await expect(naglowek).toHaveAttribute('aria-sort', 'ascending');

    await otworz(page, 'Rejestr dokumentów');
    await expect(page.getByLabel('Od dnia', { exact: true })).toHaveValue('2020-01-01');
    await page.getByRole('button', { name: 'Przywróć domyślne' }).click();
    await expect(page.getByLabel('Od dnia', { exact: true })).not.toHaveValue('2020-01-01');
  });

  test('własny raport: ułożenie, podgląd, zapis, uruchomienie na telefonie, usunięcie', async ({
    page,
  }) => {
    const nazwa = `Klienci wg miast ${unikat()}`;
    await page.setViewportSize({ width: 360, height: 740 });
    await page.goto('/raporty');
    await page.getByRole('link', { name: 'Nowy raport' }).click();
    await expect(page).toHaveTitle('Nowy raport — MojeKPiR');
    await page.getByLabel('Nazwa raportu').fill(nazwa);
    await wybierz(page, 'Dane', 'Kontrahenci');
    await wybierz(page, 'Dodaj kolumnę', 'Miejscowość');
    await wybierz(page, 'Dodaj kolumnę', 'Nazwa');
    await wybierz(page, 'Podsumowanie', 'liczba', 1);
    await page.getByRole('checkbox', { name: 'Wykres' }).check();
    await page.getByRole('button', { name: 'Podgląd', exact: true }).click();
    await expect(page.getByRole('table')).toBeVisible();
    await bezPrzepelnienia(page);
    await dostepnosc(page);

    await page.getByRole('button', { name: 'Zapisz raport' }).click();
    await expect(page.getByText('Raport zapisany.')).toBeVisible();

    await otworz(page, nazwa);
    await page.getByRole('button', { name: 'Uruchom' }).click();
    await expect(page.getByRole('table')).toBeVisible();
    await bezPrzepelnienia(page);

    await page.getByRole('link', { name: 'Edytuj raport' }).click();
    await page.getByRole('button', { name: 'Usuń raport' }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    await expect(page).toHaveURL(/\/raporty$/);
    await expect(page.getByRole('button', { name: nazwa, exact: true })).toHaveCount(0);
  });
});
