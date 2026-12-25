import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { KatalogRaportow, WynikRaportu } from '../../core/raporty/raporty.service';
import { formatujKomorke } from './format-raportu';
import { parametryDoApi, Raporty } from './raporty';

const KATALOG: KatalogRaportow = {
  formatyEksportu: ['csv', 'xlsx'],
  raporty: [
    {
      kod: 'kontrahenci.lista',
      nazwa: 'Lista kontrahentów',
      opis: 'Kontrahenci z polami własnymi.',
      parametry: [
        {
          nazwa: 'fraza',
          etykieta: 'Fraza',
          typ: 'text',
          wymagany: false,
          domyslna: null,
          opcje: null,
          maksDlugosc: 100,
          min: null,
          max: null,
        },
        {
          nazwa: 'oznaczenie',
          etykieta: 'Oznaczenie',
          typ: 'choice',
          wymagany: false,
          domyslna: null,
          opcje: [{ value: 'dostawca', label: 'Dostawca' }],
          maksDlugosc: null,
          min: null,
          max: null,
        },
        {
          nazwa: 'zarchiwizowani',
          etykieta: 'Zarchiwizowani',
          typ: 'bool',
          wymagany: false,
          domyslna: 'false',
          opcje: null,
          maksDlugosc: null,
          min: null,
          max: null,
        },
      ],
    },
  ],
};

const WYNIK: WynikRaportu = {
  kod: 'kontrahenci.lista',
  nazwa: 'Lista kontrahentów',
  kolumny: [
    { klucz: 'nazwa', etykieta: 'Nazwa', typ: 'text' },
    { klucz: 'kwota', etykieta: 'Kwota', typ: 'money' },
    { klucz: 'aktywny', etykieta: 'Aktywny', typ: 'bool' },
  ],
  wiersze: [
    ['Alfa', 1234.5, true],
    ['Beta', null, false],
  ],
  obcieto: false,
  podsumowanie: null,
};

describe('Raporty (ekran)', () => {
  beforeEach(() => localStorage.clear());
  async function start(katalog: KatalogRaportow = KATALOG) {
    TestBed.configureTestingModule({
      imports: [Raporty],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Raporty);
    fixture.detectChanges();
    http.expectOne('/api/v1/raporty').flush(katalog);
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('wyświetla katalog raportów z serwera', async () => {
    const { el, http } = await start();
    expect(el.textContent).toContain('Lista kontrahentów');
    expect(el.textContent).toContain('Kontrahenci z polami własnymi.');
    http.verify();
  });

  it('pokazuje komunikat, gdy brak raportów', async () => {
    const { el } = await start({ raporty: [], formatyEksportu: [] });
    expect(el.textContent).toContain('Brak dostępnych raportów.');
  });

  it('buduje formularz parametrów z metadanych, uruchamia raport i renderuje tabelę', async () => {
    const { el, http, fixture } = await start();
    (el.querySelector('ul.katalog button') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('input')).not.toBeNull();
    expect(el.textContent).toContain('Zarchiwizowani');
    const fraza = el.querySelector('input[type="text"]') as HTMLInputElement;
    fraza.value = 'alf';
    fraza.dispatchEvent(new Event('input'));
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const req = http.expectOne('/api/v1/raporty/kontrahenci.lista/wykonaj');
    expect(req.request.body).toEqual({ parametry: { fraza: 'alf', zarchiwizowani: 'false' } });
    req.flush(WYNIK);
    await fixture.whenStable();
    fixture.detectChanges();
    const komorki = Array.from(el.querySelectorAll('tbody td')).map((c) => c.textContent?.trim());
    expect(komorki).toContain('Alfa');
    expect(komorki.some((k) => /^1\s?234,50$/.test(k ?? ''))).toBe(true);
    expect(komorki).toContain('Tak');
    expect(el.querySelectorAll('th[scope="col"]').length).toBe(3);
    expect(el.textContent).toContain('Eksport CSV');
    expect(el.textContent).toContain('Eksport XLSX');
    http.verify();
  });

  it('nie pokazuje przycisków eksportu bez formatów z serwera (brak uprawnienia)', async () => {
    const { el, http, fixture } = await start({ ...KATALOG, formatyEksportu: [] });
    (el.querySelector('ul.katalog button') as HTMLButtonElement).click();
    fixture.detectChanges();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http.expectOne('/api/v1/raporty/kontrahenci.lista/wykonaj').flush(WYNIK);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).not.toContain('Eksport');
  });

  it('eksportuje plik w wybranym formacie i pobiera go pod nazwą z nagłówka', async () => {
    const { el, http, fixture } = await start();
    (el.querySelector('ul.katalog button') as HTMLButtonElement).click();
    fixture.detectChanges();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http.expectOne('/api/v1/raporty/kontrahenci.lista/wykonaj').flush(WYNIK);
    await fixture.whenStable();
    fixture.detectChanges();
    const zapisz = vi
      .spyOn(
        fixture.componentInstance as unknown as { zapiszPlik: (b: Blob, n: string) => void },
        'zapiszPlik',
      )
      .mockImplementation(() => undefined);
    const csv = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('CSV'),
    ) as HTMLButtonElement;
    csv.click();
    const req = http.expectOne(
      (r) =>
        r.url === '/api/v1/raporty/kontrahenci.lista/eksport' && r.params.get('format') === 'csv',
    );
    req.flush(new Blob(['a;b']), {
      headers: { 'Content-Disposition': 'attachment; filename=kontrahenci.lista-1.csv' },
    });
    await fixture.whenStable();
    expect(zapisz).toHaveBeenCalledTimes(1);
    expect((zapisz.mock.calls[0] as unknown[])[1]).toBe('kontrahenci.lista-1.csv');
    http.verify();
  });

  it('pokazuje błędy walidacji parametrów zwrócone przez serwer', async () => {
    const { el, http, fixture } = await start();
    (el.querySelector('ul.katalog button') as HTMLButtonElement).click();
    fixture.detectChanges();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http.expectOne('/api/v1/raporty/kontrahenci.lista/wykonaj').flush(
      {
        status: 400,
        title: 'Błąd',
        errors: { 'parametry.fraza': ['Minimalna długość frazy: 2.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')).not.toBeNull();
    expect(el.textContent).toContain('Minimalna długość frazy: 2.');
  });

  it('pamięta ostatnie parametry (teksty tylko w pamięci) i przywraca domyślne', async () => {
    const { el, http, fixture } = await start();
    const otworz = async () => {
      (el.querySelector('ul.katalog button') as HTMLButtonElement).click();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    const fraza = () => (el.querySelector('input[type="text"]') as HTMLInputElement).value;
    const zaznaczone = () =>
      (el.querySelector('input[type="checkbox"]') as HTMLInputElement).checked;
    await otworz();
    const pole = el.querySelector('input[type="text"]') as HTMLInputElement;
    pole.value = 'Kowalski';
    pole.dispatchEvent(new Event('input'));
    (el.querySelector('input[type="checkbox"]') as HTMLInputElement).click();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http.expectOne('/api/v1/raporty/kontrahenci.lista/wykonaj').flush(WYNIK);
    await fixture.whenStable();
    await otworz();
    expect(fraza()).toBe('Kowalski');
    expect(zaznaczone()).toBe(true);
    const zapis = Object.entries(localStorage).flat().join();
    expect(zapis).toContain('zarchiwizowani');
    expect(zapis).not.toContain('Kowalski');
    Array.from(el.querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Przywróć domyślne'))
      ?.click();
    fixture.detectChanges();
    expect(fraza()).toBe('');
    expect(zaznaczone()).toBe(false);
    expect(localStorage.length).toBe(0);
  });

  it('własne raporty są osobno, z edycją; „Nowy raport” tylko z uprawnieniem', async () => {
    const wlasny = { ...KATALOG.raporty[0]!, kod: 'wlasny.ab', nazwa: 'Moje', wlasny: true };
    const { el, fixture } = await start({
      ...KATALOG,
      raporty: [...KATALOG.raporty, wlasny],
      moznaTworzyc: true,
    });
    expect(el.textContent).toContain('Moje i firmowe');
    expect(el.querySelector('a[href="/raporty/nowy"]')).not.toBeNull();
    (el.querySelector('ul.katalog button') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('a[href="/raporty/ab/edycja"]')).not.toBeNull();
  });

  it('parametryDoApi pomija puste wartości i zamienia flagi na tekst', () => {
    const wynik = parametryDoApi(KATALOG.raporty[0]?.parametry ?? [], {
      fraza: ' ',
      oznaczenie: 'dostawca',
      zarchiwizowani: true,
    });
    expect(wynik).toEqual({ oznaczenie: 'dostawca', zarchiwizowani: 'true' });
  });

  it('formatujKomorke formatuje wg typu kolumny', () => {
    expect(formatujKomorke({ klucz: 'a', etykieta: 'a', typ: 'bool' }, false)).toBe('Nie');
    expect(formatujKomorke({ klucz: 'a', etykieta: 'a', typ: 'text' }, null)).toBe('');
    expect(formatujKomorke({ klucz: 'a', etykieta: 'a', typ: 'date' }, '2026-12-12')).toBe(
      '12.12.2026',
    );
  });

  it('formatujKomorke: pola własne (tekst z serwera) — kwota i data po polsku, reszta bez zmian', () => {
    const k = { klucz: 'pole.x', etykieta: 'x', typ: 'text' as const };
    expect(formatujKomorke(k, '1234567.50 PLN')).toBe('1\u00a0234\u00a0567,50\u00a0PLN');
    expect(formatujKomorke(k, '2026-01-01')).toBe('01.01.2026');
    expect(formatujKomorke(k, 'SPR/2026/1')).toBe('SPR/2026/1');
    expect(formatujKomorke({ ...k, klucz: 'nazwa' }, '2026-01-01')).toBe('2026-01-01');
  });
});
