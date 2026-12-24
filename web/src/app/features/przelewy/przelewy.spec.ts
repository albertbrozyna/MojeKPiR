import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { PaczkaEkran } from './paczka';
import { PaczkaFormularz } from './paczka-formularz';
import { PaczkiLista } from './paczki-lista';
import {
  PaczkaPrzelewow,
  PozycjaPaczki,
  bledyPozycji,
  etykietaPoziomu,
  etykietaStanuPaczki,
  scalPozycje,
} from './przelewy-modele';
import { PrzelewyUstawienia } from './przelewy-ustawienia';

const URL = '/api/v1/paczki-przelewow';

const POZYCJA: PozycjaPaczki = {
  id: 'x1',
  lp: 1,
  rodzaj: 'rozrachunek',
  rozrachunekId: 'r1',
  kontrahentId: 'k1',
  rachunekKontrahentaId: 'rk1',
  odbiorca: 'Dostawca SA',
  rachunekMaskowany: 'PL27…5387',
  kwota: '100.00',
  tytul: 'FV/1',
  mpp: false,
  kwotaVat: null,
  numerDokumentu: null,
  symbol: null,
  okres: null,
  wyniki: [
    { kod: 'wykaz_spoza', poziom: 'Blad', komunikat: 'Rachunku nie ma w wykazie.', stepUp: false },
  ],
  doAkceptacji: true,
  zablokowana: true,
  akceptacja: null,
  zapisId: null,
  zapisUtworzony: false,
};

const PACZKA: PaczkaPrzelewow = {
  id: 'p1',
  nazwa: 'Grudzień',
  stan: 'Robocza',
  rachunekFirmyId: 'rf1',
  dataRealizacji: '2026-12-21',
  format: 'elixir-o',
  liczbaPozycji: 1,
  suma: '100.00',
  dzienWeryfikacji: '2026-12-21',
  nazwaPliku: null,
  skrotPliku: null,
  dataZaplaty: null,
  powodAnulowania: null,
  wymagaPotwierdzenia: true,
  pozycje: [POZYCJA],
};

function akcja(id: string, enabled = true, href = `${URL}/p1/${id}`) {
  return { id, label: `Akcja ${id}`, method: 'POST', href, enabled, disabledReason: null };
}

function pole(name: string, type = 'text', options: unknown = null) {
  return {
    name,
    type,
    label: name,
    order: 1,
    section: null,
    required: false,
    minLength: null,
    maxLength: null,
    min: null,
    max: null,
    pattern: null,
    options,
    lookupSource: null,
    visible: true,
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
  };
}

const META_POZYCJI = {
  pola: [
    pole('rodzaj', 'enum', [
      { value: 'rozrachunek', label: 'Faktura' },
      { value: 'podatek', label: 'Podatek' },
      { value: 'zus', label: 'Składki ZUS' },
    ]),
    pole('rachunekKontrahentaId', 'enum', []),
    pole('okres'),
    pole('kwota', 'money'),
    pole('mpp', 'boolean'),
  ],
};

const pliki = { pobierz: vi.fn(() => Promise.resolve()) };

function uruchom<T>(typ: Type<T>, params: Record<string, string> = {}) {
  TestBed.configureTestingModule({
    imports: [typ],
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap(params)) } },
      { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(true) } },
      { provide: PlikiZSerwera, useValue: pliki },
    ],
  });
  const fixture = TestBed.createComponent(typ);
  return { fixture, http: TestBed.inject(HttpTestingController) };
}

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

function el(fixture: ComponentFixture<unknown>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function tekst(fixture: ComponentFixture<unknown>): string {
  return el(fixture).textContent.replace(/\s+/g, ' ');
}

function przycisk(fixture: ComponentFixture<unknown>, nazwa: string): HTMLButtonElement {
  const b = [...el(fixture).querySelectorAll<HTMLButtonElement>('button')].find((x) =>
    x.textContent.includes(nazwa),
  );
  expect(b, nazwa).toBeDefined();
  return b!;
}

function wpisz(fixture: ComponentFixture<unknown>, selektor: string, wartosc: string) {
  const pole = el(fixture).querySelector<HTMLInputElement>(selektor)!;
  pole.value = wartosc;
  pole.dispatchEvent(new Event('input'));
}

describe('przelewy', () => {
  beforeEach(() => pliki.pobierz.mockClear());

  it('nazywa stany i poziomy wyników', () => {
    expect(
      ['Robocza', 'Zweryfikowana', 'Wygenerowana', 'Zrealizowana', 'Anulowana', 'X'].map(
        etykietaStanuPaczki,
      ),
    ).toEqual(['robocza', 'sprawdzona', 'plik gotowy', 'zrealizowana', 'anulowana', 'X']);
    expect(['Ok', 'Ostrzezenie', 'Blad', 'Blokada', 'X'].map(etykietaPoziomu)).toEqual([
      'W porządku',
      'Uwaga',
      'Błąd',
      'Blokada',
      'X',
    ]);
  });

  it('scala przelew: MPP z dokumentu zostaje do decyzji serwera, wyłączone czyści jego dane', () => {
    const nowy = scalPozycje({ rodzaj: 'rozrachunek', rozrachunekId: 'r1' }, { mpp: false });
    expect(nowy.mpp).toBeUndefined();
    expect(
      scalPozycje({ rodzaj: 'rozrachunek', mpp: true, kwotaVat: '23.00' }, { mpp: false }),
    ).toMatchObject({ mpp: false, kwotaVat: null });
    expect(
      scalPozycje({ rodzaj: 'rozrachunek', mpp: true, kwotaVat: '23.00' }, { kwota: '1' }),
    ).toMatchObject({ mpp: true, kwotaVat: '23.00', kwota: '1' });
  });

  it('dopisuje nazwę przelewu do błędu pozycji', () => {
    const e = new HttpErrorResponse({
      status: 400,
      error: { errors: { 'pozycje[1].okres': ['Zły okres.'], format: ['x'] } },
    });
    expect(bledyPozycji(e, ['A', 'ZUS'])).toEqual(['ZUS: Zły okres.']);
    expect(bledyPozycji(new Error('x'), [])).toBeNull();
  });

  it('lista odświeża się po zmianie układu', async () => {
    const { fixture, http } = uruchom(PaczkiLista);
    fixture.detectChanges();
    http.match(() => true).forEach((r) => r.flush({ columns: [], filters: [], sorts: [] }));
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Do banku wgrywasz go samodzielnie');
    (fixture.componentInstance as unknown as { ponow(): void }).ponow();
    await ustal(fixture);
    http.expectOne((r) => r.url === `${URL}/metadane-listy`);
  });

  it('pokazuje wyniki sprawdzenia i przyjmuje akceptację ryzyka z uzasadnieniem', async () => {
    const { fixture, http } = uruchom(PaczkaEkran, { id: 'p1' });
    fixture.detectChanges();
    http.expectOne(`${URL}/p1`).flush({
      data: PACZKA,
      _actions: [
        akcja('edytuj'),
        akcja('weryfikuj'),
        akcja('generuj', false),
        akcja('akceptuj_ryzyko', true, `${URL}/p1/pozycje/{pozycjaId}/akceptuj-ryzyko`),
      ],
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Błąd: Rachunku nie ma w wykazie.');
    expect(tekst(fixture)).not.toContain('Akcja generuj');
    expect(el(fixture).querySelector('a[href="/przelewy/p1/edycja"]')).not.toBeNull();

    wpisz(fixture, 'input[name="uzasadnienie-x1"]', 'potwierdzone telefonicznie');
    przycisk(fixture, 'Akcja akceptuj_ryzyko').click();
    const zadanie = http.expectOne(`${URL}/p1/pozycje/x1/akceptuj-ryzyko`);
    expect(zadanie.request.body).toEqual({ uzasadnienie: 'potwierdzone telefonicznie' });
    zadanie.flush({});
    await ustal(fixture);
    http.expectOne(`${URL}/p1`).flush({
      data: {
        ...PACZKA,
        stan: 'Zweryfikowana',
        pozycje: [
          {
            ...POZYCJA,
            doAkceptacji: false,
            akceptacja: { o: '', uzasadnienie: 'potwierdzone telefonicznie', kody: [] },
          },
        ],
      },
      _actions: [akcja('generuj')],
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain(
      'Ryzyko zaakceptowane. Uzasadnienie: potwierdzone telefonicznie',
    );
    expect(tekst(fixture)).toContain('Potwierdź numer u kontrahenta innym kanałem');
  });

  it('po odmowie utworzenia pliku pokazuje powód i nowy stan', async () => {
    const { fixture, http } = uruchom(PaczkaEkran, { id: 'p1' });
    fixture.detectChanges();
    http
      .expectOne(`${URL}/p1`)
      .flush({ data: { ...PACZKA, stan: 'Zweryfikowana' }, _actions: [akcja('generuj')] });
    await ustal(fixture);
    przycisk(fixture, 'Akcja generuj').click();
    const zadanie = http.expectOne(`${URL}/p1/generuj`);
    expect(zadanie.request.headers.has('Idempotency-Key')).toBe(true);
    zadanie.flush(
      { title: 'Paczka ma nowe blokady.', code: 'przelewy.weryfikacja_zmieniona' },
      { status: 409, statusText: 'Conflict' },
    );
    await ustal(fixture);
    http.expectOne(`${URL}/p1`).flush({ data: PACZKA, _actions: [akcja('weryfikuj')] });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Paczka ma nowe blokady.');
    expect(tekst(fixture)).toContain('robocza');
  });

  it('pobiera plik, oznacza paczkę jako zrealizowaną i anuluje', async () => {
    const gotowa = { ...PACZKA, stan: 'Wygenerowana', nazwaPliku: 'p.txt', skrotPliku: 'ab12' };
    const { fixture, http } = uruchom(PaczkaEkran, { id: 'p1' });
    fixture.detectChanges();
    const akcje = [akcja('plik'), akcja('zrealizowana'), akcja('anuluj')];
    http.expectOne(`${URL}/p1`).flush({ data: gotowa, _actions: akcje });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('ab12');
    przycisk(fixture, 'Akcja plik').click();
    expect(pliki.pobierz).toHaveBeenCalledWith(`${URL}/p1/plik`, 'p.txt');
    await ustal(fixture);

    wpisz(fixture, 'input[name="powod"]', 'pomyłka');
    przycisk(fixture, 'Akcja anuluj').click();
    const anulowanie = http.expectOne(`${URL}/p1/anuluj`);
    expect(anulowanie.request.body).toEqual({ powod: 'pomyłka' });
    anulowanie.flush({ title: 'Nie teraz' }, { status: 422, statusText: 'x' });
    await ustal(fixture);
    http.expectOne(`${URL}/p1`).flush({ data: gotowa, _actions: akcje });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Nie teraz');

    wpisz(fixture, 'input[name="dataZaplaty"]', '2026-12-21');
    przycisk(fixture, 'Akcja zrealizowana').click();
    const realizacja = http.expectOne(`${URL}/p1/zrealizowana`);
    expect(realizacja.request.body).toEqual({ dataZaplaty: '2026-12-21' });
    realizacja.flush({});
    await ustal(fixture);
    http.expectOne(`${URL}/p1`).flush({
      data: {
        ...gotowa,
        stan: 'Zrealizowana',
        dataZaplaty: '2026-12-21',
        pozycje: [
          { ...POZYCJA, id: 'a', zapisId: 'z', zapisUtworzony: true },
          { ...POZYCJA, id: 'b', zapisId: 'z2' },
          { ...POZYCJA, id: 'c', symbol: 'PIT', okres: '2026-11' },
        ],
      },
      _actions: [],
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Paczka zrealizowana.');
    expect(tekst(fixture)).toContain('Zapłata zapisana.');
    expect(tekst(fixture)).toContain('Zapłata była już zapisana, np. z wyciągu.');
    expect(tekst(fixture)).toContain('Nie zapisano zapłaty');
  });

  it('tworzy paczkę z zobowiązania i składek', async () => {
    const { fixture, http } = uruchom(PaczkaFormularz);
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.detectChanges();
    const r = {
      id: 'r1',
      numer: 'FV/1',
      saldo: '100.00',
      waluta: 'PLN',
      termin: '2026-12-28',
      kontrahent: { id: 'k1', nazwa: 'Dostawca SA', nip: null },
    };
    http
      .expectOne((x) => x.url === '/api/v1/rozrachunki' && x.params.get('otwarte') === 'true')
      .flush({ items: [r, { ...r, id: 'eur', waluta: 'EUR' }], nextCursor: null });
    http.expectOne(`${URL}/metadane-formularza`).flush({ pola: [pole('nazwa')] });
    http.expectOne(`${URL}/metadane-pozycji`).flush(META_POZYCJI);
    await ustal(fixture);
    expect(el(fixture).querySelectorAll('mat-checkbox').length).toBe(1);
    expect(przycisk(fixture, 'Zapisz paczkę').disabled).toBe(true);
    el(fixture).querySelector<HTMLInputElement>('mat-checkbox input')!.click();
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Dostawca SA, FV/1: cała pozostała kwota');

    // Część kwoty; rachunki do wyboru pochodzą z kartoteki kontrahenta.
    przycisk(fixture, 'Zmień').click();
    http
      .expectOne('/api/v1/kontrahenci/k1/rachunki')
      .flush([{ id: 'rk1', numerMaskowany: 'PL27…', waluta: 'PLN' }]);
    await ustal(fixture);
    const ekran = fixture.componentInstance as unknown as {
      polaPozycji(): { name: string; options: { value: string }[] }[];
      edytowany(): { klucz: number } | null;
      zatwierdzPozycje(w: unknown, d: Record<string, unknown>): void;
    };
    const opcje = (nazwa: string) =>
      ekran
        .polaPozycji()
        .find((p) => p.name === nazwa)!
        .options.map((o) => o.value);
    expect(opcje('rodzaj')).toEqual(['rozrachunek']);
    expect(opcje('rachunekKontrahentaId')).toEqual(['rk1']);
    ekran.zatwierdzPozycje(ekran.edytowany(), {
      rodzaj: 'rozrachunek',
      kwota: '40.00',
      mpp: false,
    });
    await ustal(fixture);

    przycisk(fixture, 'Dodaj podatek lub składki ZUS').click();
    await ustal(fixture);
    expect(opcje('rodzaj')).toEqual(['podatek', 'zus']);
    ekran.zatwierdzPozycje(ekran.edytowany(), {
      rodzaj: 'zus',
      okres: '2026-11',
      kwota: '10.00',
      mpp: false,
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Składki ZUS, 2026-11');

    przycisk(fixture, 'Zapisz paczkę').click();
    const zadanie = http.expectOne((x) => x.url === URL && x.method === 'POST');
    expect(zadanie.request.headers.has('Idempotency-Key')).toBe(true);
    const wyslane = JSON.parse(JSON.stringify(zadanie.request.body)) as {
      pozycje: Record<string, unknown>[];
    };
    expect(wyslane.pozycje[0]).toMatchObject({ rozrachunekId: 'r1', kwota: '40.00' });
    expect(wyslane.pozycje[0]).not.toHaveProperty('mpp');
    expect(wyslane.pozycje[1]).toMatchObject({ rodzaj: 'zus', okres: '2026-11' });
    zadanie.flush(
      { title: 'Dane nieprawidłowe.', errors: { 'pozycje[1].okres': ['Brak rachunku ZUS.'] } },
      { status: 400, statusText: 'x' },
    );
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Składki ZUS, 2026-11: Brak rachunku ZUS.');

    przycisk(fixture, 'Usuń').click();
    await ustal(fixture);
    przycisk(fixture, 'Zapisz paczkę').click();
    http.expectOne((x) => x.url === URL && x.method === 'POST').flush({ id: 'nowa' });
    await ustal(fixture);
    expect(nawiguj).toHaveBeenCalledWith(['/przelewy', 'nowa']);
  });

  it('zmienia istniejącą paczkę, zachowując dane przelewów', async () => {
    const { fixture, http } = uruchom(PaczkaFormularz, { id: 'p1' });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.detectChanges();
    http
      .expectOne((x) => x.url === '/api/v1/rozrachunki')
      .flush({}, { status: 403, statusText: 'x' });
    http.expectOne(`${URL}/p1`).flush({ data: PACZKA, _actions: [] });
    http.expectOne(`${URL}/metadane-formularza`).flush({ pola: [pole('nazwa')] });
    http.expectOne(`${URL}/metadane-pozycji`).flush(META_POZYCJI);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Zapisanie zmian unieważnia sprawdzenie');
    przycisk(fixture, 'Zapisz paczkę').click();
    const zadanie = http.expectOne((x) => x.url === `${URL}/p1` && x.method === 'PUT');
    expect(zadanie.request.body).toMatchObject({
      nazwa: 'Grudzień',
      rachunekFirmyId: 'rf1',
      format: 'elixir-o',
      pozycje: [{ rozrachunekId: 'r1', rachunekKontrahentaId: 'rk1', kwota: '100.00' }],
    });
    zadanie.flush({ id: 'p1' });
  });

  it('ustawienia: zapisuje cały zestaw i usuwa rachunek ZUS po potwierdzeniu', async () => {
    const { fixture, http } = uruchom(PrzelewyUstawienia);
    const zapisane = {
      weryfikacjaObowiazkowa: true,
      dniNowegoRachunku: 14,
      rachunekZusMaskowany: 'PL20…0274',
      poziomy: { duplikat: 'Ostrzezenie' },
    };
    fixture.detectChanges();
    http
      .expectOne(`${URL}/ustawienia/metadane-formularza`)
      .flush({ pola: [pole('dniNowegoRachunku', 'integer')] });
    http.expectOne(`${URL}/ustawienia`).flush(zapisane);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('PL20…0274');
    wpisz(fixture, 'mkp-dynamic-form input', '7');
    przycisk(fixture, 'Zapisz').click();
    const zapis = http.expectOne((x) => x.method === 'PUT');
    expect(zapis.request.body).toMatchObject({
      dniNowegoRachunku: 7,
      weryfikacjaObowiazkowa: true,
      poziomy: { duplikat: 'Ostrzezenie' },
    });
    expect(zapis.request.body).not.toHaveProperty('rachunekZus');
    expect(zapis.request.body).not.toHaveProperty('rachunekZusMaskowany');
    zapis.flush(zapisane);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Zapisano.');

    przycisk(fixture, 'Usuń rachunek ZUS').click();
    await ustal(fixture);
    const usuniecie = http.expectOne((x) => x.method === 'PUT');
    expect(usuniecie.request.body).toMatchObject({ rachunekZus: '' });
    usuniecie.flush({ ...zapisane, rachunekZusMaskowany: null });
    await ustal(fixture);
    expect(tekst(fixture)).not.toContain('Zapisany rachunek składkowy');
  });
});
