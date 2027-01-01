import AxeBuilder from '@axe-core/playwright';
import { APIRequestContext, Page, expect, test } from '@playwright/test';

/** Konto właściciela firmy demo (scripts/e2e-local.sh albo `seed-demo` w compose z Demo__OwnerPassword). */
export const E2E_USER = process.env['E2E_USER'] ?? '';
export const E2E_PASSWORD = process.env['E2E_PASSWORD'] ?? '';
export const E2E_MAIL_API = process.env['E2E_MAIL_API'] ?? 'http://127.0.0.1:8025';
export const WCAG = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

/** Testy stacku wymagają prawdziwego backendu i konta demo; bez nich są pomijane (np. przy samym dev-serwerze). */
export function wymagajStacku(): void {
  test.skip(
    !process.env['E2E_BASE_URL'] || !E2E_USER,
    'Brak E2E_BASE_URL/E2E_USER — uruchom scripts/e2e-local.sh up',
  );
}

export async function zaloguj(page: Page, email = E2E_USER, haslo = E2E_PASSWORD): Promise<void> {
  await page.goto('/logowanie');
  await page.getByLabel('E-mail').fill(email);
  await page.getByLabel('Hasło').fill(haslo);
  await page.getByRole('button', { name: 'Zaloguj' }).click();
  await expect(page.getByRole('heading', { name: 'Witaj w MojeKPiR' })).toBeVisible();
}

export async function dostepnosc(page: Page): Promise<void> {
  // Kontrast w trakcie animacji (np. otwierania okna) jest zaniżony — oceniany jest stan końcowy.
  // Pytamy o stan zamiast czekać na `finished`: animacja elementu usuniętego przy zmianie strony może się nigdy nie zakończyć.
  await page.waitForFunction(() =>
    document
      .getAnimations()
      .every((a) => a.playState !== 'running' || a.effect?.getTiming().iterations === Infinity),
  );
  const wynik = await new AxeBuilder({ page }).withTags(WCAG).analyze();
  expect(
    wynik.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`),
  ).toEqual([]);
}

/** Brak poziomego przewijania całej strony (reflow, WCAG 1.4.10). */
export async function bezPrzepelnienia(page: Page): Promise<void> {
  const szerszy = await page.evaluate(
    () => document.documentElement.scrollWidth > window.innerWidth + 1,
  );
  expect(szerszy, 'strona szersza niż viewport').toBe(false);
}

/** Unikalny sufiks do danych testowych (testy mogą być uruchamiane wielokrotnie na tej samej bazie). */
export const unikat = () => Date.now().toString(36) + Math.floor(Math.random() * 1e4).toString(36);

/** NIP z poprawną sumą kontrolną i prefiksem 000 (nieprzydzielanym — dane syntetyczne, jak w trybie demo). */
export function syntetycznyNip(): string {
  const wagi = [6, 5, 7, 2, 3, 4, 5, 6, 7];
  for (;;) {
    const cyfry = [0, 0, 0, ...Array.from({ length: 6 }, () => Math.floor(Math.random() * 10))];
    const suma = cyfry.reduce((s, c, i) => s + c * (wagi[i] ?? 0), 0) % 11;
    if (suma !== 10) {
      return [...cyfry, suma].join('');
    }
  }
}

/** Czeka na wiadomość (Mailpit albo e2e/support/smtp-sink.mjs) i zwraca pierwszy link zawierający `fragment`. */
export async function linkZMaila(
  api: APIRequestContext,
  adres: string,
  fragment: string,
): Promise<string> {
  let link = '';
  await expect
    .poll(
      async () => {
        const lista = await (await api.get(`${E2E_MAIL_API}/api/v1/messages`)).json();
        const m = (lista.messages ?? []).find((x: { To: { Address: string }[] }) =>
          x.To.some((t) => t.Address.toLowerCase() === adres.toLowerCase()),
        );
        if (!m) {
          return '';
        }
        const tresc = await (await api.get(`${E2E_MAIL_API}/api/v1/message/${m.ID}`)).json();
        const tekst = `${tresc.Text ?? ''}\n${tresc.HTML ?? ''}`.replace(/&amp;/g, '&');
        link = new RegExp(`https?://[^\\s"'<>]*${fragment}[^\\s"'<>]*`).exec(tekst)?.[0] ?? '';
        return link;
      },
      { message: `mail do ${adres} z linkiem ${fragment}`, timeout: 30_000 },
    )
    .not.toBe('');
  return link;
}

/** Polski IBAN z poprawną sumą kontrolną mod 97 (numer syntetyczny; 8 cyfr rozliczeniowych 00000000 = nieprzydzielone). */
export function syntetycznyIban(): string {
  const bban =
    '00000000' + Array.from({ length: 16 }, () => Math.floor(Math.random() * 10)).join('');
  const reszta = BigInt(`${bban}252100`) % 97n;
  return `PL${String(98n - reszta).padStart(2, '0')}${bban}`;
}
