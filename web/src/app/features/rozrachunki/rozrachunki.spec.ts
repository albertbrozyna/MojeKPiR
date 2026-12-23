import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { PlatnoscEkran } from './platnosc';
import { PlatnoscFormularz } from './platnosc-formularz';
import { RozliczenieDokumentu } from './rozliczenie-dokumentu';
import { RozrachunekEkran } from './rozrachunek';
import { RozrachunekNowy } from './rozrachunek-nowy';
import {
  Platnosc,
  Rozrachunek,
  bezZnaku,
  dzis,
  etykietaStatusuRozrachunku,
  kierunekRozliczenia,
} from './rozrachunki-modele';
import { RozrachunkiLista } from './rozrachunki-lista';
import { RozniceKursowe } from './roznice-kursowe';

const URL = '/api/v1/rozrachunki';
const PLATNOSCI = '/api/v1/platnosci';

const ROZRACHUNEK: Rozrachunek = {
  id: 'r1',
  rodzaj: 'Naleznosc',
  zrodlo: 'Faktura',
  dokumentId: 'f1',
  numer: 'FV/1/2026',
  kontrahent: { id: 'k1', nazwa: 'Klient SA', nip: '1234563218' },
  dataDokumentu: '2026-11-10',
  termin: '2026-11-24',
  waluta: 'PLN',
  kwota: '1230.00',
  rozliczono: '230.00',
  saldo: '1000.00',
  status: 'CzesciowoRozliczony',
  przeterminowany: true,
  dniPoTerminie: 26,
  dataRozliczenia: null,
  uwagi: null,
  zmiany: [{ dokumentId: 'f2', numer: 'KOR/1', data: '2026-11-12', kwota: '-10.00' }],
  zaplaty: [
    {
      platnoscId: 'p1',
      data: '2026-11-20',
      kierunek: 'Wplyw',
      forma: 'przelew',
      zrodlo: 'Reczna',
      kwota: '230.00',
      opis: null,
    },
  ],
};

const PLATNOSC: Platnosc = {
  id: 'p1',
  kierunek: 'Wplyw',
  zrodlo: 'Reczna',
  data: '2026-11-20',
  kwota: '500.00',
  waluta: 'PLN',
  forma: 'przelew',
  kontrahentId: 'k1',
  kontrahentNazwa: 'Klient SA',
  opis: null,
  nierozliczono: '270.00',
  kompensataId: null,
  anulowana: false,
  powodAnulowania: null,
  alokacje: [{ rozrachunekId: 'r1', numer: 'FV/1/2026', kwota: '230.00' }],
};

function akcja(id: string, enabled = true, href = `${URL}/r1/${id}`) {
  return { id, label: `Akcja ${id}`, method: 'POST', href, enabled, disabledReason: null };
}

function pole(name: string, type = 'text') {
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
    options: null,
    lookupSource: null,
    visible: true,
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
  };
}

function uruchom<T>(typ: Type<T>, params: Record<string, string> = {}) {
  TestBed.configureTestingModule({
    imports: [typ],
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap(params)) } },
      { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(true) } },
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

function tekst(fixture: ComponentFixture<unknown>): string {
  return (fixture.nativeElement as HTMLElement).textContent.replace(/\s+/g, ' ');
}

function przycisk(fixture: ComponentFixture<unknown>, nazwa: string): HTMLButtonElement {
  const b = [
    ...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'),
  ].find((x) => x.textContent.includes(nazwa));
  expect(b, nazwa).toBeDefined();
  return b!;
}

describe('rozrachunki', () => {
  it('ustala kierunek i kwotę rozliczenia bez liczb zmiennoprzecinkowych', () => {
    expect(kierunekRozliczenia({ rodzaj: 'Naleznosc', saldo: '10.00' })).toBe('Wplyw');
    expect(kierunekRozliczenia({ rodzaj: 'Naleznosc', saldo: '-10.00' })).toBe('Wyplyw');
    expect(kierunekRozliczenia({ rodzaj: 'Zobowiazanie', saldo: '10.00' })).toBe('Wyplyw');
    expect(kierunekRozliczenia({ rodzaj: 'Zobowiazanie', saldo: '-10.00' })).toBe('Wplyw');
    expect(bezZnaku('-12345678901234.56')).toBe('12345678901234.56');
    expect(dzis(new Date(2026, 0, 5))).toBe('2026-01-05');
    expect(
      ['Otwarty', 'CzesciowoRozliczony', 'Rozliczony', 'Nadplata', 'Anulowany', 'x'].map(
        etykietaStatusuRozrachunku,
      ),
    ).toEqual([
      'do zapłaty',
      'zapłacony częściowo',
      'zapłacony',
      'nadpłata do zwrotu',
      'anulowany',
      'x',
    ]);
  });

  it('pokazuje rozrachunek, cofa przypisanie i potrąca zobowiązanie', async () => {
    const { fixture, http } = uruchom(RozrachunekEkran, { id: 'r1' });
    http
      .expectOne(`${URL}/r1`)
      .flush({ data: ROZRACHUNEK, _actions: [akcja('zaplata'), akcja('kompensata')] });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Klient SA');
    expect(tekst(fixture)).toContain('dni po terminie: 26');
    expect(tekst(fixture)).toContain('KOR/1');

    przycisk(fixture, 'Cofnij przypisanie').click();
    http.expectOne(`${PLATNOSCI}/p1/alokacje/r1`).flush({});
    (await vi.waitFor(() => http.expectOne(`${URL}/r1`))).flush({
      data: ROZRACHUNEK,
      _actions: [akcja('zaplata'), akcja('kompensata')],
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Przypisanie cofnięte');

    przycisk(fixture, 'Akcja kompensata').click();
    const lista = http.expectOne((r) => r.url === URL);
    expect(lista.request.params.get('rodzaj')).toBe('Zobowiazanie');
    expect(lista.request.params.get('kontrahentId')).toBe('k1');
    const inne = { ...ROZRACHUNEK, id: 'z1', numer: 'Z/1', rodzaj: 'Zobowiazanie' };
    lista.flush({
      items: [inne, { ...inne, id: 'z2', numer: 'Z/2', waluta: 'EUR' }],
      nextCursor: null,
    });
    await ustal(fixture);
    expect(tekst(fixture)).not.toContain('Z/2');
    (fixture.nativeElement as HTMLElement)
      .querySelector<HTMLButtonElement>('button[aria-label="Potrąć z Z/1"]')!
      .click();
    const zadanie = http.expectOne(`${URL}/kompensata`);
    expect(zadanie.request.body).toEqual({
      naleznoscId: 'r1',
      zobowiazanieId: 'z1',
      data: dzis(),
    });
    zadanie.flush([]);
    (await vi.waitFor(() => http.expectOne(`${URL}/r1`))).flush({
      data: ROZRACHUNEK,
      _actions: [],
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Potrącenie zapisane');
    expect(tekst(fixture)).not.toContain('Cofnij przypisanie');
  });

  it('podpowiada zapłatę rozrachunku i ponawia ją z tym samym kluczem po awarii sieci', async () => {
    const { fixture, http } = uruchom(PlatnoscFormularz);
    fixture.componentRef.setInput('rozrachunek', ROZRACHUNEK);
    const zapisane: Platnosc[] = [];
    fixture.componentInstance.zapisano.subscribe((p) => zapisane.push(p));
    fixture.detectChanges();
    http
      .expectOne(`${PLATNOSCI}/metadane-formularza`)
      .flush({ pola: [pole('kierunek'), pole('data', 'date'), pole('kwota', 'money')] });
    await ustal(fixture);
    przycisk(fixture, 'Zapisz').click();
    const pierwsze = http.expectOne(PLATNOSCI);
    expect(pierwsze.request.body).toMatchObject({
      kierunek: 'Wplyw',
      kwota: '1000.00',
      alokacje: [{ rozrachunekId: 'r1' }],
    });
    pierwsze.error(new ProgressEvent('error'));
    await ustal(fixture);
    przycisk(fixture, 'Zapisz').click();
    const drugie = http.expectOne(PLATNOSCI);
    expect(drugie.request.headers.get('Idempotency-Key')).toBe(
      pierwsze.request.headers.get('Idempotency-Key'),
    );
    drugie.flush(PLATNOSC);
    await ustal(fixture);
    expect(zapisane).toEqual([PLATNOSC]);
  });

  it('przypisuje płatność tylko do pasujących rozrachunków i anuluje ją z powodem', async () => {
    const { fixture, http } = uruchom(PlatnoscEkran, { id: 'p1' });
    const akcje = [
      akcja('przypisz', true, `${PLATNOSCI}/p1/alokacje`),
      akcja('anuluj', true, `${PLATNOSCI}/p1/anuluj`),
    ];
    http.expectOne(`${PLATNOSCI}/p1`).flush({ data: PLATNOSC, _actions: akcje });
    (await vi.waitFor(() => http.expectOne((r) => r.url === URL))).flush({
      items: [ROZRACHUNEK, { ...ROZRACHUNEK, id: 'r2', numer: 'NADPLATA', saldo: '-5.00' }],
      nextCursor: null,
    });
    await ustal(fixture);
    expect(tekst(fixture)).not.toContain('NADPLATA');
    przycisk(fixture, 'Przypisz').click();
    const zadanie = http.expectOne(`${PLATNOSCI}/p1/alokacje`);
    expect(zadanie.request.body).toEqual({ rozrachunekId: 'r1' });
    zadanie.flush({});
    (await vi.waitFor(() => http.expectOne(`${PLATNOSCI}/p1`))).flush({
      data: { ...PLATNOSC, nierozliczono: '0.00' },
      _actions: [akcja('anuluj', true, `${PLATNOSCI}/p1/anuluj`)],
    });
    await ustal(fixture);

    const powod = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'input[name="powod"]',
    )!;
    powod.value = 'pomyłka';
    powod.dispatchEvent(new Event('input'));
    przycisk(fixture, 'Akcja anuluj').click();
    const anulowanie = http.expectOne(`${PLATNOSCI}/p1/anuluj`);
    expect(anulowanie.request.body).toEqual({ powod: 'pomyłka' });
    anulowanie.flush({});
    (await vi.waitFor(() => http.expectOne(`${PLATNOSCI}/p1`))).flush({
      data: { ...PLATNOSC, anulowana: true, powodAnulowania: 'pomyłka', alokacje: [] },
      _actions: [],
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Płatność anulowana. Powód: pomyłka');
  });

  it('nowa płatność otwiera zapisaną, a nowy rozrachunek swój widok', async () => {
    const { fixture, http } = uruchom(PlatnoscEkran);
    fixture.detectChanges();
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    http.expectOne(`${PLATNOSCI}/metadane-formularza`).flush({ pola: [pole('kierunek')] });
    await ustal(fixture);
    przycisk(fixture, 'Zapisz').click();
    http.expectOne(PLATNOSCI).flush(PLATNOSC);
    await ustal(fixture);
    expect(nawigacja).toHaveBeenCalledWith(['/platnosci', 'p1']);

    TestBed.resetTestingModule();
    const nowy = uruchom(RozrachunekNowy);
    nowy.fixture.detectChanges();
    const nawigacja2 = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    nowy.http.expectOne(`${URL}/metadane-formularza`).flush({ pola: [pole('numer')] });
    await ustal(nowy.fixture);
    przycisk(nowy.fixture, 'Zapisz').click();
    nowy.http.expectOne(URL).flush(ROZRACHUNEK);
    await ustal(nowy.fixture);
    expect(nawigacja2).toHaveBeenCalledWith(['/rozrachunki', 'r1']);
  });

  it('płatność w walucie pokazuje różnice kursowe i ostrzega o kursie banku', async () => {
    const { fixture, http } = uruchom(PlatnoscEkran, { id: 'p1' });
    http.expectOne(`${PLATNOSCI}/p1`).flush({ data: { ...PLATNOSC, waluta: 'EUR' }, _actions: [] });
    const zadanie = await vi.waitFor(() =>
      http.expectOne((r) => r.url === '/api/v1/roznice-kursowe'),
    );
    expect(zadanie.request.params.get('platnoscId')).toBe('p1');
    zadanie.flush({
      items: [
        {
          id: 'x1',
          platnoscId: 'p1',
          numer: 'FV/1/2026',
          rodzaj: 'Ujemna',
          waluta: 'EUR',
          kwotaWaluty: '100.00',
          kursDokumentu: '4.35',
          kursZaplaty: '4.20',
          tabelaNbp: null,
          kursDoWyjasnienia: true,
          kwota: '15.00',
          cofnieta: false,
        },
      ],
      nextCursor: null,
    });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Ujemna (koszt)');
    expect(tekst(fixture)).toContain('odbiega od średniego kursu NBP');
  });

  it('różnice kursowe: przeliczenie zakresu i błąd serwera', async () => {
    const { fixture, http } = uruchom(RozniceKursowe);
    fixture.detectChanges();
    await ustal(fixture);
    przycisk(fixture, 'Przelicz').click();
    http.expectOne('/api/v1/roznice-kursowe/przelicz').flush({ zmian: 3, obcieto: true });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Zmian: 3.');
    expect(tekst(fixture)).toContain('podziel go');
    przycisk(fixture, 'Przelicz').click();
    http
      .expectOne('/api/v1/roznice-kursowe/przelicz')
      .flush({ title: 'Brak kursu.' }, { status: 422, statusText: 'Unprocessable' });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Brak kursu.');
  });

  it('lista pokazuje salda i uzupełnia starsze dokumenty', async () => {
    const { fixture, http } = uruchom(RozrachunkiLista);
    const saldo = {
      waluta: 'PLN',
      naleznosci: '100.00',
      naleznosciPrzeterminowane: '40.00',
      zobowiazania: '7.00',
      zobowiazaniaPrzeterminowane: '0.00',
      bilans: '93.00',
    };
    fixture.detectChanges();
    http.expectOne(`${URL}/salda`).flush([saldo]);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Do otrzymania: 100,00');
    przycisk(fixture, 'Uzupełnij').click();
    http.expectOne(`${URL}/uzupelnij`).flush({ dodano: 3, obcieto: false });
    (await vi.waitFor(() => http.expectOne(`${URL}/salda`))).flush([saldo]);
    await ustal(fixture);
    expect(tekst(fixture)).toContain('Dopisano dokumentów: 3');
  });

  it('stan zapłaty dokumentu znika bez uprawnienia', async () => {
    const { fixture, http } = uruchom(RozliczenieDokumentu);
    fixture.componentRef.setInput('dokumentId', 'f1');
    fixture.detectChanges();
    http
      .expectOne((r) => r.url === URL && r.params.get('dokumentId') === 'f1')
      .flush({ items: [ROZRACHUNEK], nextCursor: null });
    await ustal(fixture);
    expect(tekst(fixture)).toContain('zapłacony częściowo');

    TestBed.resetTestingModule();
    const bez = uruchom(RozliczenieDokumentu);
    bez.fixture.componentRef.setInput('dokumentId', 'f1');
    bez.fixture.detectChanges();
    bez.http.expectOne((r) => r.url === URL).flush({}, { status: 403, statusText: 'Forbidden' });
    await ustal(bez.fixture);
    expect(tekst(bez.fixture).trim()).toBe('');
  });
});
