import { expect, test } from '@playwright/test';
import { bezPrzepelnienia, dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('załączniki: wyszukiwanie, karta pliku i tagi', () => {
  wymagajStacku();

  test('plik dodany do kontrahenta da się otagować, znaleźć, usunąć i przywrócić', async ({
    page,
  }) => {
    const nazwa = `umowa-${unikat()}.txt`;
    await zaloguj(page);
    await page.goto('/kontrahenci');
    await page.locator('tbody a').first().click();
    await expect(page.getByRole('heading', { name: 'Załączniki' })).toBeVisible();
    await page
      .getByLabel('Dodaj plik (lub przeciągnij tutaj)')
      .setInputFiles({ name: nazwa, mimeType: 'text/plain', buffer: Buffer.from(`test ${nazwa}`) });
    const wiersz = page.getByRole('listitem').filter({ hasText: nazwa });
    await expect(wiersz).toBeVisible();

    await wiersz.getByRole('link', { name: 'Opis i tagi' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(nazwa);
    const tag = `t${unikat()}`;
    await page.getByLabel('Tagi (oddzielone przecinkami)').fill(`umowa, ${tag}`);
    await page.getByRole('button', { name: 'Zapisz opis i tagi' }).click();
    await expect(page.getByText('Zapisano opis i tagi.')).toBeVisible();
    await dostepnosc(page);
    await bezPrzepelnienia(page);

    await page.getByTestId('nowa-wersja').setInputFiles({
      name: nazwa,
      mimeType: 'text/plain',
      buffer: Buffer.from(`druga wersja ${nazwa}`),
    });
    await expect(page.getByTestId('wersja-2')).toBeVisible();
    const pobieranie = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Pobierz wersję 1' }).click();
    expect((await pobieranie).suggestedFilename()).toBe(nazwa);

    await page.goto('/zalaczniki');
    await page.getByLabel('Tag', { exact: true }).fill(tag);
    await page.getByRole('button', { name: 'Filtruj' }).click();
    await expect(page.locator('tbody a')).toHaveCount(1);
    await page.locator('tbody a').click();

    await page.getByRole('button', { name: 'Usuń', exact: true }).click();
    await page.getByRole('dialog').getByRole('button').last().click();
    await expect(page.getByText('Plik jest usunięty.')).toBeVisible();
    await page.getByRole('button', { name: 'Przywróć' }).click();
    await expect(page.getByText('Plik jest usunięty.')).toBeHidden();
  });
});
