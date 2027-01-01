import { expect, test } from '@playwright/test';
import { bezPrzepelnienia, dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

test.describe('faktury cykliczne: od formularza do szkicu', () => {
  wymagajStacku();

  test('harmonogram pokazuje najbliższe faktury, daje się uruchomić i tworzy szkic', async ({
    page,
  }) => {
    await zaloguj(page);
    await page.goto('/faktury-cykliczne');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Faktury cykliczne');
    await dostepnosc(page);

    await page.getByRole('link', { name: 'Dodaj fakturę cykliczną' }).click();
    await page.getByRole('textbox', { name: 'Nazwa', exact: true }).fill(`Abonament ${unikat()}`);
    await page.getByRole('combobox', { name: 'Kontrahent' }).fill('Beta');
    await page.getByRole('option', { name: /Beta Wzór/ }).click();
    const pozycja = page.getByRole('region', { name: 'Pozycja 1' });
    await pozycja
      .getByRole('textbox', { name: 'Nazwa towaru lub usługi' })
      .fill('Opieka {miesiac} {rok}');
    await pozycja.getByLabel(/^Cena jednostkowa/).fill('250');
    await pozycja.getByRole('combobox', { name: /Stawka VAT/ }).click();
    await page.getByRole('option', { name: /^23/ }).click();
    await page.getByRole('button', { name: 'Pokaż najbliższe faktury' }).click();
    const podglad = page.getByRole('region', { name: 'Najbliższe faktury' });
    await expect(podglad.getByRole('listitem').first()).toContainText('307,50');
    await expect(podglad).not.toContainText('{miesiac}');
    await dostepnosc(page);
    await page.setViewportSize({ width: 360, height: 740 });
    await bezPrzepelnienia(page);

    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Faktura cykliczna');
    await page.getByRole('button', { name: 'Uruchom' }).click();
    await expect(page.getByRole('main').getByRole('status')).toContainText('Uruchomiono');
    await page.getByRole('button', { name: 'Przygotuj szkic teraz' }).click();
    await expect(page.getByRole('main').getByRole('status')).toContainText('Szkic jest gotowy');
    await bezPrzepelnienia(page);
    await dostepnosc(page);
    await page.getByRole('link', { name: /pokaż szkic/ }).click();
    await expect(page.getByRole('button', { name: 'Zapisz szkic' })).toBeVisible();

    await page.getByRole('button', { name: 'Powtarzaj tę fakturę' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Nowa faktura cykliczna');
  });
});
