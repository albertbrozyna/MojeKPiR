import { expect, test } from '@playwright/test';
import { bezPrzepelnienia, dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('pozycje katalogu na fakturze', () => {
  wymagajStacku();

  test('zapisuje pozycję w katalogu z faktury, a potem wybiera ją klawiaturą na nowej', async ({
    page,
  }) => {
    const nazwa = `Montaż ${unikat()}`;
    await zaloguj(page);

    await page.goto('/faktury/nowa');
    const pozycja = page.getByRole('region', { name: 'Pozycja 1' });
    await pozycja.getByLabel('Nazwa towaru lub usługi').fill(nazwa);
    await pozycja.getByLabel('Cena jednostkowa').fill('99.99');
    await pozycja.getByLabel('Stawka VAT').click();
    await page.getByRole('option', { name: '23%' }).click();
    await pozycja.getByRole('button', { name: 'Zapisz pozycję w katalogu' }).click();
    const nowa = page.getByRole('region', { name: 'Nowa pozycja katalogu' });
    await expect(nowa.getByLabel('Nazwa')).toHaveValue(nazwa);
    await nowa.getByLabel('Rodzaj').click();
    await page.getByRole('option', { name: 'Usługa' }).click();
    await nowa.getByLabel('Jednostka').click();
    await page
      .getByRole('option')
      .filter({ hasText: /\S{2,}/ })
      .first()
      .click();
    await dostepnosc(page);
    await nowa.getByRole('button', { name: 'Zapisz w katalogu' }).click();
    await expect(pozycja.getByRole('link', { name: 'Pozycja z katalogu' })).toBeVisible();

    await page.goto('/faktury/nowa');
    const szukaj = pozycja.getByRole('combobox', { name: 'Wybierz z katalogu' });
    await szukaj.fill(nazwa);
    const opcja = page.getByRole('option', { name: new RegExp(nazwa) });
    await expect(opcja).toBeVisible();
    await dostepnosc(page);
    await szukaj.press('ArrowDown');
    await szukaj.press('Enter');
    await expect(pozycja.getByLabel('Nazwa towaru lub usługi')).toHaveValue(nazwa);
    await expect(pozycja.getByLabel('Cena jednostkowa')).toHaveValue('99.99');
    await expect(pozycja.getByRole('link', { name: 'Pozycja z katalogu' })).toBeVisible();
    await dostepnosc(page);
  });

  test('telefon: wyszukiwarka katalogu mieści się na ekranie', async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 740 });
    await zaloguj(page);
    await page.goto('/faktury/nowa');
    // Etykieta leży na polu i przekazuje mu dotknięcie, a Playwright uznaje ją za przeszkodę.
    await page.getByRole('combobox', { name: 'Wybierz z katalogu' }).click({ force: true });
    await expect(page.getByRole('option').first()).toBeVisible();
    await bezPrzepelnienia(page);
    await dostepnosc(page);
  });
});
