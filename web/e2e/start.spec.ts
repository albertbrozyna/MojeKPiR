import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

test('ekran startowy ładuje się i spełnia WCAG 2.1 AA (axe)', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Witaj w MojeKPiR' })).toBeVisible();

  const wyniki = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
    .analyze();
  expect(wyniki.violations).toEqual([]);
});

test('brak danych uwierzytelniających w storage dostępnym z JS', async ({ page }) => {
  await page.goto('/');
  const storage = await page.evaluate(() => ({
    local: Object.keys(localStorage),
    session: Object.keys(sessionStorage),
    cookies: document.cookie,
  }));
  expect(storage).toEqual({ local: [], session: [], cookies: '' });
});
