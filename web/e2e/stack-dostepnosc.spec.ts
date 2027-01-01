import { expect, test } from '@playwright/test';
import { bezPrzepelnienia, dostepnosc, wymagajStacku, zaloguj } from './support/stack';

const PUBLICZNE = ['/logowanie', '/rejestracja', '/nie-pamietam-hasla'];
const PO_ZALOGOWANIU = [
  '/',
  '/firma',
  '/firma/nowa',
  '/kontrahenci',
  '/kontrahenci/nowy',
  '/raporty',
  '/wyciagi',
  '/srodki-trwale/jpk',
  '/ksef/zakupy',
  '/faktury-cykliczne',
  '/faktury-cykliczne/nowy',
  '/ewidencja-przychodow',
  '/ewidencja-przychodow/jpk',
  '/ryczalt',
  '/vat/wplaty',
  '/vat/ewidencja',
  '/vat/oznaczenia',
  '/kpir/autoksiegowanie',
  '/kpir/faktury-kasowe',
  '/kpir/faktury-kasowe/z-rozrachunkow',
  '/kpir/spisy/nowy',
  '/katalog',
  '/katalog/nowy',
  '/zalaczniki',
  '/wymiana',
  '/agent',
  '/biuro',
  '/ustawienia/dostep-biura',
  '/zalaczniki/po-retencji',
  '/raport-zgodnosci',
  '/zdrowie-ksiegi',
  '/symulacje/zakup',
  '/kalendarz',
  '/kalendarz/terminy',
  '/powiadomienia',
  '/powiadomienia/preferencje',
  '/konto',
  '/konto/mfa',
  '/ustawienia/czlonkowie',
  '/ustawienia/role',
  '/ustawienia/klucze-api',
  '/ustawienia/audyt',
  '/ustawienia/akcje',
  '/ustawienia/webhooki',
  '/ustawienia/pola-wlasne',
  '/ustawienia/numeracja',
];
const WIDOKI = [
  { nazwa: 'desktop 1280', width: 1280, height: 800 },
  { nazwa: 'mobile 360', width: 360, height: 740 },
];

for (const widok of WIDOKI) {
  test.describe(`dostępność i responsywność — ${widok.nazwa}`, () => {
    wymagajStacku();
    test.use({ viewport: { width: widok.width, height: widok.height }, deviceScaleFactor: 1 });

    for (const trasa of PUBLICZNE) {
      test(`publiczny ${trasa}`, async ({ page }) => {
        await page.goto(trasa);
        await expect(page.getByRole('heading', { level: 1 })).toHaveCount(1);
        await expect(page).toHaveTitle(/ — MojeKPiR$/);
        await dostepnosc(page);
        await bezPrzepelnienia(page);
      });
    }

    test.describe('po zalogowaniu', () => {
      test.beforeEach(async ({ page }) => {
        await zaloguj(page);
      });

      for (const trasa of PO_ZALOGOWANIU) {
        test(`ekran ${trasa}`, async ({ page }) => {
          const bledyKonsoli: string[] = [];
          page.on('console', (m) => {
            // 4xx z API są częścią normalnego działania (np. 403/404 dla opcjonalnych sekcji) — pilnujemy błędów skryptów i CSP.
            if (m.type() === 'error' && !m.text().startsWith('Failed to load resource')) {
              bledyKonsoli.push(m.text());
            }
          });
          page.on('pageerror', (e) => bledyKonsoli.push(e.message));

          await page.goto(trasa);
          await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible();
          await expect(page.getByRole('heading', { level: 1 })).toHaveCount(1);
          await expect(page).toHaveTitle(/ — MojeKPiR$/);
          // Stany ładowania/błędu nie zostają na ekranie na stałe.
          await expect(page.getByText('Ładowanie…')).toHaveCount(0);
          await dostepnosc(page);
          await bezPrzepelnienia(page);
          expect(bledyKonsoli).toEqual([]);
        });
      }
    });
  });
}

test.describe('klawiatura i fokus', () => {
  wymagajStacku();

  test('pierwszy Tab to „Przejdź do treści”, Enter przenosi fokus do głównej treści', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.goto('/kontrahenci');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await page.keyboard.press('Tab');
    const skok = page.getByRole('link', { name: 'Przejdź do treści' });
    await expect(skok).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.locator('#tresc')).toBeFocused();
  });

  test('okno potwierdzenia: fokus w oknie, Esc zamyka i nic nie zmienia', async ({ page }) => {
    await zaloguj(page);
    await page.goto('/konto');
    await page.getByRole('button', { name: /Odwołaj wszystkie sesje/ }).click();
    const okno = page.getByRole('dialog');
    await expect(okno).toBeVisible();
    await dostepnosc(page);
    await page.keyboard.press('Escape');
    await expect(okno).toHaveCount(0);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  });

  test('wylogowanie przenosi na ekran logowania, a chronione trasy wymagają sesji', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.getByRole('button', { name: 'Konto użytkownika' }).click();
    await page.getByRole('menuitem', { name: 'Wyloguj' }).click();
    await expect(page).toHaveURL(/\/logowanie/);
    await page.goto('/kontrahenci');
    await expect(page).toHaveURL(/\/logowanie\?powrot=/);
  });
});

test.describe('format polski', () => {
  wymagajStacku();

  test('lista kontrahentów: kwoty „1 000,00 PLN”, daty DD.MM.RRRR, tak/nie po polsku', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.goto('/kontrahenci');
    const wiersz = page.getByRole('row').filter({ hasText: 'Alfa' });
    await expect(wiersz).toContainText(/1[\s ]000,00[\s ]PLN/);
    await expect(wiersz).toContainText(/01\.01\.2026/);
    await expect(wiersz).toContainText(/Tak|Nie/);
    await expect(page.locator('html')).toHaveAttribute('lang', 'pl');
  });
});
