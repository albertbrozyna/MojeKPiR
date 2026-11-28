import AxeBuilder from '@axe-core/playwright';
import { Page, expect, test } from '@playwright/test';

const KONTEKST = {
  contractVersion: '1',
  userId: '00000000-0000-0000-0000-000000000001',
  email: 'jan@example.com',
  emailConfirmed: true,
  channel: 'session',
  authenticationMethods: ['pwd'],
  authTime: null,
  activeFirm: { id: '00000000-0000-0000-0000-0000000000f1', nazwa: 'Firma A' },
  firms: [{ id: '00000000-0000-0000-0000-0000000000f1', nazwa: 'Firma A' }],
  mfaEnabled: false,
  mfaRequired: false,
  navigation: [
    {
      kod: 'role',
      etykieta: 'Role i uprawnienia',
      sciezka: '/ustawienia/role',
      ikona: null,
      wymaganeUprawnienie: null,
      kolejnosc: 1,
      grupa: 'Ustawienia',
    },
  ],
  features: {},
};

/** Mock BFF/API — e2e UI bez backendu; pełny przepływ na stacku compose (E2E_BASE_URL) w F1a-2. */
async function mockApi(page: Page, opcje: { zalogowany: boolean }) {
  let zalogowany = opcje.zalogowany;
  await page.route('**/bff/csrf', (r) => r.fulfill({ json: { headerName: 'X-CSRF', token: 't' } }));
  await page.route('**/bff/login', (r) => {
    zalogowany = true;
    return r.fulfill({ json: { authenticated: true, tenantId: null } });
  });
  await page.route('**/api/v1/me/kontekst', (r) =>
    zalogowany ? r.fulfill({ json: KONTEKST }) : r.fulfill({ status: 401, json: {} }),
  );
}

const WCAG = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

test('niezalogowany trafia na logowanie, strona spełnia WCAG 2.1 AA (axe)', async ({ page }) => {
  await mockApi(page, { zalogowany: false });
  await page.goto('/');
  await expect(page).toHaveURL(/\/logowanie\?powrot=%2F$/);
  await expect(page.getByRole('heading', { name: 'Logowanie' })).toBeVisible();
  expect((await new AxeBuilder({ page }).withTags(WCAG).analyze()).violations).toEqual([]);
});

test('logowanie → ekran startowy z menu z serwera, axe, brak danych w storage', async ({
  page,
}) => {
  await mockApi(page, { zalogowany: false });
  await page.goto('/logowanie');
  await page.getByLabel('E-mail').fill('jan@example.com');
  await page.getByLabel('Hasło').fill('Haslo-testowe-123');
  await page.getByRole('button', { name: 'Zaloguj' }).click();

  await expect(page.getByRole('heading', { name: 'Witaj w MojeKPiR' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Role i uprawnienia' })).toBeVisible();
  expect((await new AxeBuilder({ page }).withTags(WCAG).analyze()).violations).toEqual([]);

  const storage = await page.evaluate(() => ({
    local: Object.keys(localStorage),
    session: Object.keys(sessionStorage),
    cookies: document.cookie,
  }));
  expect(storage).toEqual({ local: [], session: [], cookies: '' });
});
