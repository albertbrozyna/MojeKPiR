import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  Harmonogram,
  TerminHarmonogramu,
  Wystawienie,
  etykietaRytmu,
  etykietaStatusu,
  etykietaTrybu,
  etykietaWyniku,
  opiszBlad,
  scalDane,
} from './cykliczne-modele';
import { HarmonogramEkran } from './harmonogram';
import { HarmonogramFormularz } from './harmonogram-formularz';
import { HarmonogramyLista } from './harmonogramy-lista';

const URL = '/api/v1/faktury-cykliczne';

const HARMONOGRAM: Harmonogram = {
  id: 'h1',
  nazwa: 'Abonament',
  kontrahentId: 'k1',
  kontrahentNazwa: 'Klient SA',
  status: 'Aktywny',
  tryb: 'Szkic',
  wymagaPotwierdzenia: false,
  czestotliwosc: 'Miesiac',
  co: 1,
  nastepnyTermin: '2027-01-31',
  nastepnaData: '2027-01-29',
  wystawiono: 2,
  liczbaWystawien: 12,
  dataKonca: null,
  waluta: 'PLN',
  powod: null,
  potwierdzenie: null,
  dane: {
    nazwa: 'Abonament',
    ukryte: 'zostaje',
    pozycje: [
      {
        nazwa: 'Hosting',
        cenaJednostkowa: '100',
        pozycjaKataloguId: 't1',
        zmianyCeny: [{ od: '2027-02-01', cena: '110' }],
      },
    ],
  },
  odcisk: 'abc',
};

const TERMIN: TerminHarmonogramu = {
  termin: '2027-01-31',
  dataWystawienia: '2027-01-29',
  okresOd: '2027-01-01',
  okresDo: '2027-01-31',
  pominiety: false,
  zalegly: false,
  dataSprzedazy: '2027-01-31',
  terminPlatnosci: '2027-02-12',
  waluta: 'PLN',
  netto: '100.00',
  vat: '23.00',
  brutto: '123.00',
  uwagi: null,
  pozycje: [{ nazwa: 'Hosting styczeń', ilosc: '1', jednostka: 'mies', wartosc: '100.00' }],
  ostrzezenia: [],
  blad: null,
};

const WPIS: Wystawienie = {
  id: 'w1',
  termin: '2026-12-31',
  dataWystawienia: '2026-12-31',
  okresOd: '2026-12-01',
  okresDo: '2026-12-31',
  wynik: 'Wystawiona',
  fakturaId: 'f1',
  fakturaNumer: 'FV/1/2026',
  brutto: '123.00',
  waluta: 'PLN',
  uwaga: null,
  automat: true,
};

function akcja(id: string, method = 'POST', href = `${URL}/h1/${id}`) {
  return { id, label: `Akcja ${id}`, method, href, enabled: true, disabledReason: null };
}

function pole(name: string, required = false) {
  return {
    name,
    type: 'text',
    label: name,
    order: 1,
    section: null,
    required,
    minLength: null,
    maxLength: null,
    min: null,
    max: null,
    pattern: null,
    options: null,
    lookupSource: null,
    visible: true,
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
  };
}

const META = {
  pola: [pole('nazwa', true)],
  polaPozycji: [pole('nazwa', true), pole('cenaJednostkowa')],
  katalog: false,
};

function uruchom<T>(
  typ: Type<T>,
  params: Record<string, string> = {},
  zapytanie: Record<string, string> = {},
) {
  TestBed.configureTestingModule({
    imports: [typ],
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      {
        provide: ActivatedRoute,
        useValue: {
          paramMap: of(convertToParamMap(params)),
          snapshot: { queryParamMap: convertToParamMap(zapytanie) },
        },
      },
      { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(true) } },
    ],
  });
  const fixture = TestBed.createComponent(typ);
  const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  return { fixture, http: TestBed.inject(HttpTestingController), nawigacja };
}

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

const el = (f: ComponentFixture<unknown>) => f.nativeElement as HTMLElement;
const tekst = (f: ComponentFixture<unknown>) => el(f).textContent.replace(/\s+/g, ' ');

function przycisk(fixture: ComponentFixture<unknown>, nazwa: string): HTMLButtonElement {
  const b = [...el(fixture).querySelectorAll<HTMLButtonElement>('button')].find((x) =>
    x.textContent.includes(nazwa),
  );
  expect(b, nazwa).toBeDefined();
  return b!;
}

async function karta(
  h: Partial<Harmonogram> = {},
  akcje: unknown[] = [],
  terminy = [TERMIN],
  historia = [WPIS],
) {
  const s = uruchom(HarmonogramEkran, { id: 'h1' });
  s.fixture.detectChanges();
  const wczytaj = async () => {
    s.http.expectOne(`${URL}/h1`).flush({ data: { ...HARMONOGRAM, ...h }, _actions: akcje });
    s.http.expectOne(`${URL}/h1/terminy`).flush(terminy);
    s.http.expectOne(`${URL}/h1/historia`).flush({ items: historia, nextCursor: 'dalej' });
    await ustal(s.fixture);
  };
  await wczytaj();
  return { ...s, wczytaj };
}

describe('faktury cykliczne', () => {
  it('opisuje stan, tryb, wynik i częstotliwość', () => {
    expect(['Roboczy', 'Aktywny', 'Wstrzymany', 'Zakonczony', 'X'].map(etykietaStatusu)).toEqual([
      'nieuruchomiona',
      'aktywna',
      'wstrzymana',
      'zakończona',
      'X',
    ]);
    expect(['Szkic', 'Wystaw', 'WystawIWyslij', 'X'].map(etykietaTrybu)[3]).toBe('X');
    expect(etykietaWyniku({ ...WPIS, wynik: 'Szkic', automat: false })).toContain('ręcznie');
    expect(
      ['Szkic', 'ZaleglySzkic', 'Pominiety', 'X'].map((wynik) =>
        etykietaWyniku({ ...WPIS, wynik }),
      ),
    ).toEqual(['szkic', 'szkic po terminie', 'termin pominięty', 'X']);
    expect(
      ['Tydzien', 'Miesiac', 'Kwartal', 'Rok', 'X'].flatMap((czestotliwosc) => [
        etykietaRytmu({ czestotliwosc, co: 1 }),
        etykietaRytmu({ czestotliwosc, co: 2 }),
      ]),
    ).toEqual([
      'co tydzień',
      'co 2 tyg.',
      'co miesiąc',
      'co 2 mies.',
      'co kwartał',
      'co 2 kw.',
      'co rok',
      'co 2 lata',
      'X',
      'X',
    ]);
  });

  it('scala dane: pola ukryte układem zostają, przepis bez podstawy zwolnienia znika', () => {
    const dotad = { ukryte: 1, podstawaZwolnieniaPrzepis: 'art. 113', pozycje: [] };
    expect(scalDane(dotad, { nazwa: 'A' }, [])).toEqual({
      ukryte: 1,
      nazwa: 'A',
      podstawaZwolnieniaPrzepis: null,
      pozycje: [],
    });
    expect(
      scalDane({ ...dotad, podstawaZwolnieniaKod: 'x' }, {}, [])['podstawaZwolnieniaPrzepis'],
    ).toBe('art. 113');
  });

  it('pokazuje wyjaśnienie odmowy z serwera zamiast ogólnego komunikatu', () => {
    const e = (code: string) =>
      new HttpErrorResponse({ status: 409, error: { code, title: 'Sprawdź jeszcze raz.' } });
    expect(opiszBlad(e('cykliczne.odcisk_nieaktualny')).komunikat).toBe('Sprawdź jeszcze raz.');
    expect(opiszBlad(e('inny')).komunikat).not.toBe('Sprawdź jeszcze raz.');
  });

  it('lista odświeża się po zmianie układu', async () => {
    const { fixture, http } = uruchom(HarmonogramyLista);
    fixture.detectChanges();
    http.match(() => true).forEach((r) => r.flush({ columns: [], filters: [], sorts: [] }));
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Do KSeF wysyłasz ją samodzielnie');
    (fixture.componentInstance as unknown as { ponow(): void }).ponow();
    await ustal(fixture);
    http.expectOne((r) => r.url === `${URL}/metadane-listy`);
  });

  it('karta pokazuje terminy i historię, a pominięcie i przywrócenie używa adresu terminu', async () => {
    const { fixture, http, wczytaj } = await karta({}, [
      akcja('pomin', 'POST', `${URL}/h1/terminy/{termin}/pomin`),
    ]);
    expect(tekst(fixture)).toContain('29.01.2027');
    expect(tekst(fixture)).toContain('Hosting styczeń');
    expect(el(fixture).querySelector('a[href="/faktury/f1"]')?.textContent).toContain('FV/1/2026');
    przycisk(fixture, 'Pomiń termin').click();
    http.expectOne({ method: 'POST', url: `${URL}/h1/terminy/2027-01-31/pomin` }).flush({});
    await ustal(fixture);
    await wczytaj();
    expect(tekst(fixture)).toContain('Termin pominięty.');

    przycisk(fixture, 'Pokaż starsze').click();
    http
      .expectOne((r) => r.url === `${URL}/h1/historia` && r.params.get('cursor') === 'dalej')
      .flush({
        items: [{ ...WPIS, id: 'w0', fakturaId: null, fakturaNumer: null, uwaga: 'Uwaga.' }],
        nextCursor: null,
      });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('szkic usunięto');
    expect(tekst(fixture)).not.toContain('Pokaż starsze');
  });

  it('przywraca pominięty termin i pokazuje błąd przyszłej faktury', async () => {
    const { fixture, http } = await karta(
      {},
      [akcja('pomin', 'POST', `${URL}/h1/terminy/{termin}/pomin`)],
      [
        { ...TERMIN, pominiety: true },
        { ...TERMIN, termin: '2027-02-28', brutto: null, blad: 'Kontrahent jest zarchiwizowany.' },
      ],
    );
    expect(tekst(fixture)).toContain('Kontrahent jest zarchiwizowany.');
    przycisk(fixture, 'Przywróć termin').click();
    http.expectOne({ method: 'DELETE', url: `${URL}/h1/terminy/2027-01-31/pomin` });
  });

  it('zgoda na automat obejmuje dane widoczne na ekranie, a odmowa odświeża kartę', async () => {
    const { fixture, http, wczytaj } = await karta(
      { tryb: 'WystawIWyslij', wymagaPotwierdzenia: true },
      [akcja('wlacz_automat', 'POST', `${URL}/h1/automat`), akcja('wylacz_automat', 'DELETE')],
    );
    expect(tekst(fixture)).toContain('Nie wyśle jej do KSeF');
    expect(tekst(fixture)).toContain('potwierdź automat ponownie');
    przycisk(fixture, 'Akcja wlacz_automat').click();
    const zadanie = http.expectOne(`${URL}/h1/automat`);
    expect(zadanie.request.body).toEqual({ tryb: 'WystawIWyslij', odcisk: 'abc' });
    zadanie.flush(
      { code: 'cykliczne.odcisk_nieaktualny', title: 'Dane zmieniły się.' },
      { status: 409, statusText: 'Conflict' },
    );
    await ustal(fixture);
    await wczytaj();
    expect(el(fixture).querySelector('[role="alert"]')?.textContent).toContain(
      'Dane zmieniły się.',
    );
  });

  it('wznawia z decyzją o zaległych terminach i pokazuje powód wstrzymania', async () => {
    const { fixture, http } = await karta(
      {
        status: 'Wstrzymany',
        powod: { kod: 'x', komunikat: 'Kontrahent jest zarchiwizowany.', o: '' },
      },
      [akcja('wznow')],
      [{ ...TERMIN, zalegly: true }],
      [],
    );
    expect(tekst(fixture)).toContain('Program wstrzymał faktury: Kontrahent jest zarchiwizowany.');
    expect(tekst(fixture)).toContain('Przygotuj szkice za terminy, które minęły');
    przycisk(fixture, 'Akcja wznow').click();
    expect(http.expectOne(`${URL}/h1/wznow`).request.body).toEqual({ zalegle: true });
  });

  it('usuwa po potwierdzeniu', async () => {
    const { fixture, http, nawigacja } = await karta({ status: 'Roboczy' }, [
      akcja('uruchom'),
      akcja('usun', 'DELETE', `${URL}/h1`),
    ]);
    przycisk(fixture, 'Akcja usun').click();
    await ustal(fixture);
    http.expectOne({ method: 'DELETE', url: `${URL}/h1` }).flush(null);
    await ustal(fixture);
    expect(nawigacja).toHaveBeenCalledWith(['/faktury-cykliczne']);
  });

  it('formularz z faktury pokazuje podgląd i zapisuje nowy harmonogram', async () => {
    const { fixture, http, nawigacja } = uruchom(HarmonogramFormularz, {}, { faktura: 'f1' });
    fixture.detectChanges();
    http.expectOne(`${URL}/z-faktury/f1`).flush(HARMONOGRAM.dane);
    await ustal(fixture);
    http.expectOne(`${URL}/metadane-formularza`).flush(META);
    await ustal(fixture);
    http
      .expectOne(`${URL}/zmienne`)
      .flush([{ kod: 'miesiac', opis: 'Nazwa miesiąca', przyklad: 'grudzień' }]);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('{miesiac} — Nazwa miesiąca (grudzień)');

    przycisk(fixture, 'Pokaż najbliższe faktury').click();
    const podglad = http.expectOne(`${URL}/podglad`);
    expect(podglad.request.body).toMatchObject({
      nazwa: 'Abonament',
      ukryte: 'zostaje',
      pozycje: [
        {
          nazwa: 'Hosting',
          pozycjaKataloguId: 't1',
          zmianyCeny: [{ od: '2027-02-01', cena: '110' }],
        },
      ],
    });
    podglad.flush([TERMIN]);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('29.01.2027');

    przycisk(fixture, 'Zapisz').click();
    const zapis = http.expectOne({ method: 'POST', url: URL });
    expect(zapis.request.headers.has('Idempotency-Key')).toBe(true);
    zapis.flush(HARMONOGRAM);
    await ustal(fixture);
    expect(nawigacja).toHaveBeenCalledWith(['/faktury-cykliczne', 'h1']);
  });

  it('edycja ostrzega o utracie zgody i pokazuje błędy przy polach pozycji', async () => {
    const { fixture, http } = uruchom(HarmonogramFormularz, { id: 'h1' });
    fixture.detectChanges();
    http.expectOne(`${URL}/h1`).flush({ data: { ...HARMONOGRAM, tryb: 'Wystaw' }, _actions: [] });
    await ustal(fixture);
    http.expectOne(`${URL}/metadane-formularza`).flush(META);
    await ustal(fixture);
    http.expectOne(`${URL}/zmienne`).flush([]);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('dopóki nie potwierdzisz automatu ponownie');

    przycisk(fixture, 'Zaplanuj zmianę ceny').click();
    await ustal(fixture);
    przycisk(fixture, 'Zapisz').click();
    await ustal(fixture);
    http.expectNone({ method: 'PUT', url: `${URL}/h1` });
    expect(tekst(fixture)).toContain('uzupełnij zaplanowane zmiany ceny');
    [...el(fixture).querySelectorAll<HTMLButtonElement>('button')]
      .filter((b) => b.textContent.includes('Usuń zmianę ceny'))
      .at(-1)!
      .click();
    await ustal(fixture);

    przycisk(fixture, 'Dodaj pozycję').click();
    await ustal(fixture);
    [...el(fixture).querySelectorAll<HTMLButtonElement>('button')]
      .filter((b) => b.textContent.includes('Usuń pozycję'))
      .at(-1)!
      .click();
    await ustal(fixture);
    przycisk(fixture, 'Zapisz').click();
    http.expectOne({ method: 'PUT', url: `${URL}/h1` }).flush(
      {
        code: 'cykliczne.niepoprawny',
        title: 'Dane harmonogramu są niepoprawne.',
        errors: { 'pozycje[0].nazwa': ['Nieznane zmienne: {x}.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Dane harmonogramu są niepoprawne.');
    expect(tekst(fixture)).toContain('Nieznane zmienne: {x}.');
  });
});
