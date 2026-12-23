import { Locator, Page, expect, test } from '@playwright/test';
import { readFile } from 'node:fs/promises';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

/** Klik, po którym czekamy na zakończenie żądania zmieniającego dostosowania (bez wyścigu z następną nawigacją). */
async function kliknijIPoczekaj(
  page: Page,
  przycisk: Locator,
  zPotwierdzeniem = false,
): Promise<void> {
  if (zPotwierdzeniem) {
    await przycisk.click();
  }
  await Promise.all([
    page.waitForResponse(
      (r) => r.url().includes('/api/v1/akcje/dostosowania') && r.request().method() !== 'GET',
    ),
    zPotwierdzeniem ? page.getByRole('button', { name: 'Potwierdź' }).click() : przycisk.click(),
  ]);
}

test.describe('raporty i dostosowanie akcji', () => {
  wymagajStacku();
  test.beforeEach(async ({ page }) => {
    await zaloguj(page);
  });

  test('raport „Lista kontrahentów”: uruchomienie, filtr i eksport CSV', async ({ page }) => {
    await page.goto('/raporty');
    await expect(page).toHaveTitle('Raporty — MojeKPiR');
    await page.getByRole('button', { name: 'Lista kontrahentów' }).click();
    await page.getByLabel('Fraza (nazwa lub NIP)').fill('Alfa');
    await page.getByRole('button', { name: 'Uruchom' }).click();

    const wynik = page.getByRole('table').filter({ hasText: 'Alfa' });
    await expect(wynik).toBeVisible();
    await expect(wynik.getByRole('row')).toHaveCount(2); // nagłówek + jeden kontrahent
    // Polski format kwot: separator tysięcy (spacja nierozdzielająca), przecinek dziesiętny.
    await expect(wynik).toContainText(/1[\s\u00a0]000,00[\s\u00a0]PLN/);
    await expect(wynik).toContainText('01.01.2026');
    await dostepnosc(page);

    const [csv] = await Promise.all([
      page.waitForEvent('download'),
      page.getByRole('button', { name: /CSV/ }).click(),
    ]);
    expect(csv.suggestedFilename()).toMatch(/\.csv$/);
    const tresc = await readFile((await csv.path()) ?? '', 'utf8');
    expect(tresc).toContain('Alfa');
    expect(tresc.split(/\r?\n/).filter(Boolean).length).toBe(2);
  });

  test('akcje: zmiana etykiety, ukrycie i przywrócenie domyślnych (zakres: tylko ja)', async ({
    page,
  }) => {
    const otworz = async () => {
      await page.goto('/ustawienia/akcje');
      await page.getByLabel('Typ zasobu').first().click();
      await page.getByRole('option', { name: 'Kontrahent', exact: true }).click();
    };
    const nowaEtykieta = `Do archiwum ${unikat()}`;
    await page.goto('/ustawienia/akcje');
    await expect(page).toHaveTitle('Przyciski i akcje — MojeKPiR');
    await dostepnosc(page);
    await otworz();

    await page.getByRole('button', { name: /^Archiwizuj archiwizuj/ }).click();
    // Pozostałość po przerwanym przebiegu: najpierw czysty stan.
    const przywroc = page.getByRole('button', { name: 'Przywróć domyślne' });
    if (await przywroc.isVisible().catch(() => false)) {
      await kliknijIPoczekaj(page, przywroc, true);
      await page.getByRole('button', { name: /^Archiwizuj archiwizuj/ }).click();
    }
    await page.getByLabel('Etykieta', { exact: true }).fill(nowaEtykieta);
    await kliknijIPoczekaj(page, page.getByRole('button', { name: 'Zapisz', exact: true }).first());

    await page.goto('/kontrahenci');
    await page.getByRole('link', { name: /Alfa/ }).click();
    await expect(page.getByRole('button', { name: nowaEtykieta })).toBeVisible();

    // Ukrycie przycisku.
    await otworz();
    await page.getByRole('button', { name: /^Archiwizuj archiwizuj/ }).click();
    await page.getByRole('checkbox', { name: 'Ukryj przycisk' }).check();
    await kliknijIPoczekaj(page, page.getByRole('button', { name: 'Zapisz', exact: true }).first());
    await page.goto('/kontrahenci');
    await page.getByRole('link', { name: /Alfa/ }).click();
    await expect(page.getByRole('button', { name: nowaEtykieta })).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Archiwizuj', exact: true })).toHaveCount(0);

    // Przywrócenie domyślnych (z potwierdzeniem, jeśli jest) — dane demo wracają do stanu wyjściowego.
    await otworz();
    await page.getByRole('button', { name: /^Archiwizuj archiwizuj/ }).click();
    await kliknijIPoczekaj(page, page.getByRole('button', { name: 'Przywróć domyślne' }), true);
    await page.goto('/kontrahenci');
    await page.getByRole('link', { name: /Alfa/ }).click();
    await expect(page.getByRole('button', { name: 'Archiwizuj', exact: true })).toBeVisible();
  });
});
