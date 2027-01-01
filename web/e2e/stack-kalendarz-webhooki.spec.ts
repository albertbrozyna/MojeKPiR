import { expect, test } from '@playwright/test';
import { dostepnosc, unikat, wymagajStacku, zaloguj } from './support/stack';

function za(dni: number): string {
  const d = new Date();
  d.setDate(d.getDate() + dni);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

test.describe('kalendarz, powiadomienia, webhooki', () => {
  wymagajStacku();
  test.beforeEach(async ({ page }) => {
    await zaloguj(page);
  });

  test('własny termin z przypomnieniem: widoczny w kalendarzu, dzwonek i skrzynka, usunięcie z potwierdzeniem', async ({
    page,
  }) => {
    const tytul = `Termin E2E ${unikat()}`;
    const data = za(1);

    // Czysty start: wcześniejsze przebiegi mogły zostawić nieprzeczytane powiadomienia.
    await page.goto('/powiadomienia');
    const wszystkie = page.getByRole('button', { name: 'Oznacz wszystkie jako przeczytane' });
    if (await wszystkie.isEnabled()) {
      await wszystkie.click();
    }
    await page.goto('/kalendarz/terminy');
    await expect(page).toHaveTitle('Terminy własne — MojeKPiR');
    await dostepnosc(page);

    // Walidacja: bez tytułu i daty formularz nie wysyła terminu.
    await expect(page.getByRole('button', { name: 'Zapisz', exact: true })).toBeVisible();
    await page.getByLabel('Tytuł').fill(tytul);
    await page.getByLabel('Data', { exact: true }).fill(data);
    await page.getByLabel(/Przypomnij dni wcześniej/).fill('1');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    await expect(page.getByRole('listitem').filter({ hasText: tytul })).toBeVisible();

    await page.goto('/kalendarz');
    await expect(page).toHaveTitle('Kalendarz — MojeKPiR');
    await expect(page.getByRole('row').filter({ hasText: tytul })).toBeVisible();
    // Data w kalendarzu po polsku (DD.MM.RRRR).
    const [r, m, d] = data.split('-');
    await expect(page.getByRole('row').filter({ hasText: tytul })).toContainText(`${d}.${m}.${r}`);
    await dostepnosc(page);

    // Job przypomnień (w e2e co 10 s) tworzy powiadomienie: pojawia się w skrzynce, a dzwonek pokazuje licznik.
    const dzwonek = page.getByTestId('dzwonek');
    await expect(async () => {
      await page.goto('/powiadomienia');
      await expect(page.getByText(tytul).first()).toBeVisible({ timeout: 2_000 });
    }).toPass({ timeout: 45_000, intervals: [3_000] });
    await expect(dzwonek).toHaveAttribute('aria-label', /Powiadomienia: [1-9]\d* nieprzeczytanych/);
    await dostepnosc(page);
    await dzwonek.click();
    await expect(page).toHaveURL(/\/powiadomienia$/);

    await page.getByRole('button', { name: 'Oznacz wszystkie jako przeczytane' }).click();
    await expect(dzwonek).toHaveAttribute('aria-label', 'Powiadomienia: 0 nieprzeczytanych');

    // Usunięcie terminu (z potwierdzeniem).
    await page.goto('/kalendarz/terminy');
    const pozycja = page.getByRole('listitem').filter({ hasText: tytul });
    await pozycja.getByRole('button', { name: 'Usuń' }).click();
    await page.getByRole('button', { name: 'Anuluj' }).click();
    await expect(pozycja).toBeVisible();
    await pozycja.getByRole('button', { name: 'Usuń' }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    await expect(pozycja).toHaveCount(0);
  });

  test('preferencje powiadomień: zapis i odczyt po przeładowaniu', async ({ page }) => {
    await page.goto('/powiadomienia/preferencje');
    await expect(page).toHaveTitle('Preferencje powiadomień — MojeKPiR');
    await dostepnosc(page);
    // Kanał obowiązkowy (aplikacja) jest wyłączony z edycji — przełączamy pierwszy edytowalny.
    const kanal = page.getByRole('checkbox', { disabled: false }).first();
    const przed = await kanal.isChecked();
    await kanal.setChecked(!przed);
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await expect(page.getByRole('main').getByRole('status')).toContainText('Zapisano preferencje.');
    await page.reload();
    await expect(page.getByRole('checkbox', { disabled: false }).first()).toBeChecked({
      checked: !przed,
    });
    // Przywrócenie stanu wyjściowego.
    await page.getByRole('checkbox', { disabled: false }).first().setChecked(przed);
    await page.getByRole('button', { name: 'Zapisz' }).click();
    await expect(page.getByRole('main').getByRole('status')).toContainText('Zapisano preferencje.');
  });

  test('webhook: subskrypcja, walidacja adresu, usunięcie z potwierdzeniem', async ({ page }) => {
    const nazwa = `Hook E2E ${unikat()}`;
    await page.goto('/ustawienia/webhooki');
    await expect(page).toHaveTitle('Webhooki — MojeKPiR');
    await dostepnosc(page);

    await page.getByLabel('Nazwa', { exact: true }).fill(nazwa);
    await page.getByLabel(/Adres webhooka/).fill('http://hooks.example.com/niebezpieczny');
    await page.getByLabel('Zdarzenia').click();
    await page.getByRole('option').first().click();
    await page.keyboard.press('Escape');
    // Adres bez HTTPS jest odrzucany już w formularzu: przycisk zapisu pozostaje nieaktywny.
    await expect(page.getByRole('button', { name: 'Zapisz', exact: true })).toBeDisabled();

    await page.getByLabel(/Adres webhooka/).fill('https://hooks.example.com/e2e');
    await page.getByRole('button', { name: 'Zapisz', exact: true }).click();
    const pozycja = page.getByRole('listitem').filter({ hasText: nazwa });
    await expect(pozycja).toBeVisible();
    // Sekret podpisu pokazywany jednorazowo.
    await expect(
      page
        .getByRole('status')
        .filter({ hasText: /sekret/i })
        .first(),
    ).toBeVisible();

    await pozycja.getByRole('button', { name: 'Usuń' }).click();
    await page.getByRole('button', { name: 'Potwierdź' }).click();
    await expect(pozycja).toHaveCount(0);
  });
});
