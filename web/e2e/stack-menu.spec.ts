import { expect, test } from '@playwright/test';
import { wymagajStacku, zaloguj } from './support/stack';

test.describe('każdy ekran z menu', () => {
  wymagajStacku();

  test('otwiera się z danymi firmy demo bez błędów', async ({ page }) => {
    test.setTimeout(180_000);
    const nawigacja = page.waitForResponse(
      async (r) =>
        r.ok() && r.url().endsWith('/me/kontekst') && (await r.text()).includes('"faktury"'),
    );
    await zaloguj(page);
    const n = (await (await nawigacja).json()) as { navigation: { sciezka: string }[] };
    const adresy = n.navigation.map((i) => i.sciezka);
    expect(adresy.length).toBeGreaterThan(30);

    const usterki: string[] = [];
    page.on('pageerror', (e) => usterki.push(`${page.url()}: ${e.message}`));
    page.on('console', (m) => {
      // 404 stanu początkowego oznacza „jeszcze nie podano” i ekran firmy to obsługuje.
      // Firma demo nie jest na ryczałcie: rozliczenie roczne odpowiada 422, a ekran pokazuje powód jako notatkę.
      const oczekiwany = /\/firma\/stan-poczatkowy$|\/ryczalt\/rozliczenie-roczne\?/.test(
        m.location().url,
      );
      if (m.type() === 'error' && !oczekiwany)
        usterki.push(`${page.url()}: ${m.text().slice(0, 200)}`);
    });
    for (const adres of adresy) {
      await page.goto(adres);
      await page
        .locator('main h1')
        .waitFor({ timeout: 5_000 })
        .catch(() => usterki.push(`${adres}: brak jednego nagłówka h1`));
      await page.waitForLoadState('networkidle');
      for (const b of await page.locator('main [role=alert]').allInnerTexts()) {
        if (b.trim()) usterki.push(`${adres}: ${b}`);
      }
      if (new URL(page.url()).pathname !== adres) usterki.push(`${adres}: trafia na ${page.url()}`);
    }
    expect(usterki).toEqual([]);
  });
});
