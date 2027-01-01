import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { EwidencjaPrzychodow } from './ewidencja';
import { MiesiaceEwidencji } from './miesiace-ewidencji';
import {
  RyczaltOkresu,
  daneWpisu,
  etykietaStopy,
  komunikatOstrzezeniaRyczaltu,
} from './ryczalt-modele';
import { RyczaltJpk } from './ryczalt-jpk';
import { RyczaltOkresStrona } from './ryczalt-okres';
import { RyczaltOkresy } from './ryczalt-okresy';
import { WpisEwidencjiStrona } from './wpis-ewidencji';

const API = '/api/v1/ewidencja-przychodow';
const LISTA = { columns: [], filters: [], sorts: [] };
const ROK = new Date().getFullYear();
const zapytaj = vi.fn();

function pole(name: string, type = 'text', editable = true) {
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
    editable,
    visibleWhen: null,
    requiredWhen: null,
  };
}

function utworz<T>(typ: Type<T>, parametry: Record<string, string> = {}) {
  zapytaj.mockReset().mockResolvedValue(true);
  const paramMap = convertToParamMap(parametry);
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: ActivatedRoute, useValue: { paramMap: of(paramMap), snapshot: { paramMap } } },
      { provide: Potwierdzenie, useValue: { zapytaj } },
    ],
  });
  const fixture: ComponentFixture<T> = TestBed.createComponent(typ);
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  return {
    el,
    http: TestBed.inject(HttpTestingController),
    ustal: async () => {
      await new Promise((r) => setTimeout(r));
      await fixture.whenStable();
      fixture.detectChanges();
    },
    kliknij: (tekst: string) =>
      [...el.querySelectorAll('button')].find((b) => b.textContent?.includes(tekst))!.click(),
    wpisz: (name: string, wartosc: string) => {
      const pole = el.querySelector<HTMLInputElement>(`input[name="${name}"]`)!;
      pole.value = wartosc;
      pole.dispatchEvent(new Event('input'));
    },
  };
}

const akcja = (id: string) => ({
  id,
  label: id,
  method: 'POST',
  href: '',
  enabled: true,
  disabledReason: null,
});

const wpis = (zmiany = {}) => ({
  id: 'w1',
  status: 'Roboczy',
  rodzaj: 'Zwykly',
  rok: 2026,
  lp: null,
  dataWpisu: null,
  dataPrzychodu: '2026-03-05',
  numerKsef: null,
  numerDowodu: 'FV/1',
  identyfikatorKontrahenta: null,
  kwoty: { '12': '100.00' },
  kolumny: {},
  razem: '100.00',
  uwagi: null,
  powiazanyWpisId: null,
  uzasadnienie: null,
  ...zmiany,
});

const META = {
  pola: [
    pole('dataPrzychodu', 'date'),
    pole('numerDowodu'),
    pole('kwoty.12', 'money'),
    pole('kwoty.8_5', 'money'),
  ],
  uklad: null,
};

describe('ryczalt-modele', () => {
  it('formatuje stopy, pomija puste kwoty i tłumaczy ostrzeżenia', () => {
    expect(['12_5', '12.50', '3', '8.5'].map(etykietaStopy)).toEqual([
      '12,5%',
      '12,5%',
      '3%',
      '8,5%',
    ]);
    expect(daneWpisu({ kwoty: { '12': '1.00', '3': null, '17': '' } })).toEqual({
      zbiorczy: false,
      kwoty: { '12': '1.00' },
    });
    for (const k of [
      'ewidencja_otwarta',
      'rok_w_toku',
      'limit',
      'limit_kwartalny',
      'stan_poczatkowy',
      'zawieszenie',
    ]) {
      expect(komunikatOstrzezeniaRyczaltu(`ryczalt.ostrzezenie.${k}`)).not.toContain('ryczalt.');
    }
    expect(komunikatOstrzezeniaRyczaltu('X')).toBe('X');
  });
});

describe('EwidencjaPrzychodow', () => {
  it('buduje listę bieżącego roku z metadanych', async () => {
    const s = utworz(EwidencjaPrzychodow);
    s.http
      .expectOne((r) => r.url === `${API}/metadane-listy`)
      .flush({ ...LISTA, filters: [{ name: 'rok', label: 'Rok', type: 'decimal' }] });
    await s.ustal();
    const dane = s.http.expectOne((r) => r.url === API);
    expect(dane.request.params.get('rok')).toBe(String(ROK));
  });
});

describe('WpisEwidencjiStrona', () => {
  async function wczytaj(data: ReturnType<typeof wpis>, ...akcje: string[]) {
    const s = utworz(WpisEwidencjiStrona, { id: 'w1' });
    s.http.expectOne(`${API}/w1`).flush({ data, _actions: akcje.map(akcja) });
    await s.ustal();
    const meta = s.http.expectOne((r) => r.url === `${API}/metadane-formularza`);
    expect(meta.request.params.get('naDzien')).toBe('2026-03-05');
    meta.flush(META);
    await s.ustal();
    return s;
  }

  it('dodaje zapis z kwotami wg stawek i kluczem idempotencji', async () => {
    const s = utworz(WpisEwidencjiStrona);
    s.http.expectOne((r) => r.url === `${API}/metadane-formularza`).flush(META);
    await s.ustal();
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    s.el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const post = s.http.expectOne({ method: 'POST', url: API });
    expect(post.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(post.request.body).toMatchObject({ zbiorczy: false, kwoty: {} });
    post.flush(wpis());
    await s.ustal();
    expect(nawigacja).toHaveBeenCalledWith(['/ewidencja-przychodow', 'w1']);
  });

  it('księguje szkic po potwierdzeniu i pokazuje błąd serwera', async () => {
    const s = await wczytaj(wpis(), 'zaksieguj', 'usun');
    s.kliknij('Zaksięguj');
    await s.ustal();
    const post = s.http.expectOne(`${API}/zaksieguj`);
    expect(post.request.body).toEqual({ ids: ['w1'] });
    post.flush({ title: 'Miesiąc jest zamknięty' }, { status: 422, statusText: 'x' });
    await s.ustal();
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('Miesiąc jest zamknięty');
  });

  it('usuwa szkic po potwierdzeniu', async () => {
    const s = await wczytaj(wpis(), 'usun');
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    s.kliknij('Usuń szkic');
    await s.ustal();
    s.http.expectOne({ method: 'DELETE', url: `${API}/w1` }).flush(null);
    await s.ustal();
    expect(nawigacja).toHaveBeenCalledWith(['/ewidencja-przychodow']);
  });

  it('pokazuje kolumny zaksięgowanego zapisu i stornuje z uzasadnieniem', async () => {
    const s = await wczytaj(
      wpis({ status: 'Zaksiegowany', lp: 7, kolumny: { '12_5': '1500.00' }, razem: '1500.00' }),
      'storno',
    );
    expect(s.el.querySelector('h1')?.textContent).toContain('7/2026');
    expect(s.el.querySelector('dl')?.textContent).toContain('12,5%');
    expect(s.el.querySelector('mkp-dynamic-form')).toBeNull();
    const przycisk = [...s.el.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Wystornuj'),
    )!;
    expect(przycisk.disabled).toBe(true);
    s.wpisz('uzasadnienie', 'Błędna kwota');
    await s.ustal();
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    przycisk.click();
    await s.ustal();
    const post = s.http.expectOne(`${API}/w1/storno`);
    expect(post.request.body).toMatchObject({ uzasadnienie: 'Błędna kwota' });
    post.flush(wpis({ id: 'w2' }));
    await s.ustal();
    expect(nawigacja).toHaveBeenCalledWith(['/ewidencja-przychodow', 'w2']);
  });
});

describe('MiesiaceEwidencji', () => {
  const miesiac = (m: number, zmiany = {}) => ({
    rok: ROK,
    miesiac: m,
    zamkniety: false,
    szkice: 0,
    zaksiegowane: 1,
    przychod: '100.00',
    uzasadnienie: null,
    ...zmiany,
  });

  it('księguje szkice, a zamknięty miesiąc otwiera z uzasadnieniem', async () => {
    const s = utworz(MiesiaceEwidencji);
    const kolumna = (name: string, type: string, options: unknown = null) => ({
      name,
      label: name,
      type,
      options,
    });
    const meta = () => s.http.expectOne(`${API}/okresy/metadane-listy`);
    // Kolejność i widoczność kolumn wyznacza serwer (układ użytkownika lub firmy).
    meta().flush({
      ...LISTA,
      columns: [
        kolumna('miesiac', 'text'),
        kolumna('przychod', 'money'),
        kolumna('zamkniety', 'enum', [
          { value: 'true', label: 'Zamknięty' },
          { value: 'false', label: 'Otwarty' },
        ]),
      ],
    });
    const lista = () => s.http.expectOne((r) => r.url === `${API}/okresy`);
    lista().flush([miesiac(1, { zamkniety: true }), miesiac(2, { szkice: 2 })]);
    await s.ustal();
    const wiersz = s.el.querySelector('tbody tr')!;
    expect(wiersz.querySelector('th')?.textContent).toContain(`${ROK}-01`);
    expect(wiersz.querySelectorAll('td')[0]?.textContent).toContain('100,00');
    expect(wiersz.querySelectorAll('td')[1]?.textContent).toContain('Zamknięty');
    expect(s.el.querySelector('mkp-dostosuj-widok')).toBeTruthy();
    s.kliknij('Zaksięguj szkice');
    await s.ustal();
    const ksieguj = s.http.expectOne(`${API}/zaksieguj`);
    expect(ksieguj.request.body).toEqual({ okres: `${ROK}-02` });
    ksieguj.flush([]);
    await s.ustal();
    lista().flush([miesiac(1, { zamkniety: true }), miesiac(2)]);
    await s.ustal();
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Szkice zaksięgowane');

    s.kliknij('Zamknij');
    await s.ustal();
    s.http
      .expectOne(`${API}/okresy/${ROK}/2/zamknij`)
      .flush({ title: 'Miesiąc jeszcze trwa' }, { status: 422, statusText: 'x' });
    await s.ustal();
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('Miesiąc jeszcze trwa');

    s.kliknij('Otwórz…');
    await s.ustal();
    s.wpisz('uzasadnienie', 'Spóźniona faktura');
    await s.ustal();
    s.kliknij('Otwórz miesiąc');
    const otworz = s.http.expectOne(`${API}/okresy/${ROK}/1/otworz`);
    expect(otworz.request.body).toEqual({ uzasadnienie: 'Spóźniona faktura' });
    otworz.flush({});
    await s.ustal();
    lista().flush([miesiac(1), miesiac(2)]);
    await s.ustal();
    expect(s.el.querySelector('input[name=uzasadnienie]')).toBeNull();
  });
});

const POZYCJA = {
  stopa: '12',
  przychod: '10000.00',
  odliczenia: '1000.00',
  podstawa: '9000',
  podatek: '1080',
};

describe('RyczaltOkresy', () => {
  it('pokazuje dane do PIT-28, a błąd innego roku nie zasłania listy', async () => {
    const s = utworz(RyczaltOkresy);
    s.http.expectOne('/api/v1/ryczalt/okresy/metadane-listy').flush(LISTA);
    const roczne = () => s.http.expectOne((r) => r.url === '/api/v1/ryczalt/rozliczenie-roczne');
    s.http
      .expectOne('/api/v1/ryczalt/rozliczenie-roczne/metadane-formularza')
      .flush({ pola: [pole('nadplata', 'money', false)], uklad: null });
    roczne().flush({
      rok: ROK,
      nadplata: '1712.00',
      termin: '2027-04-30',
      pozycje: [POZYCJA],
      ostrzezenia: ['ryczalt.ostrzezenie.rok_w_toku'],
    });
    await s.ustal();
    expect(s.el.querySelector<HTMLInputElement>('mkp-dynamic-form input')?.value).toContain(
      '712,00',
    );
    expect(s.el.querySelectorAll('mkp-dostosuj-widok').length).toBe(2);
    expect(s.el.querySelector('mkp-ryczalt-stawki')?.textContent).toContain('12%');
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('prognoza');

    s.kliknij('Następny rok');
    roczne().flush({ title: 'Firma nie jest na ryczałcie' }, { status: 422, statusText: 'x' });
    await s.ustal();
    expect(s.el.querySelector('mkp-dynamic-form')).toBeNull();
    expect(s.el.textContent).toContain('Firma nie jest na ryczałcie');
    expect(s.el.querySelector('mkp-dynamic-list')).toBeTruthy();
  });
});

describe('RyczaltOkresStrona', () => {
  const OKRES: RyczaltOkresu = {
    okres: '2026-11',
    status: 'Robocze',
    wersja: 0,
    ryczalt: '1080',
    pozycje: [POZYCJA],
    ostrzezenia: ['ryczalt.ostrzezenie.ewidencja_otwarta'],
    wersje: [],
  };

  it('zatwierdza kwotę widzianą na ekranie', async () => {
    const s = utworz(RyczaltOkresStrona, { okres: '2026-11' });
    const url = '/api/v1/ryczalt/okresy';
    s.http.expectOne(`${url}/2026-11`).flush(OKRES);
    await s.ustal();
    s.http
      .expectOne(`${url}/metadane-formularza`)
      .flush({ pola: [pole('ryczalt', 'money', false), pole('uzasadnienie')], uklad: null });
    await s.ustal();
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('nie jest zamknięta');
    s.kliknij('Zatwierdź ryczałt');
    await s.ustal();
    const post = s.http.expectOne(`${url}/2026-11/zatwierdz`);
    expect(post.request.body).toMatchObject({ ryczalt: '1080' });
    post.flush({
      ...OKRES,
      status: 'Zatwierdzone',
      wersja: 1,
      wersje: [
        { wersja: 1, zatwierdzonoO: '2026-12-10T10:00:00Z', ryczalt: '1080', uzasadnienie: null },
      ],
    });
    await s.ustal();
    expect(s.el.textContent).toContain('Ryczałt zatwierdzony.');
    expect(s.el.querySelector('ul')?.textContent).toContain('080,00');
    expect(s.el.textContent).not.toContain('Zatwierdź korektę');
  });
});

describe('RyczaltJpk', () => {
  const url = '/api/v1/jpk/ewp';
  const meta = { pola: [pole('celZlozenia'), pole('rok')], uklad: null };

  it('generuje plik za poprzedni rok, pokazuje ostrzeżenia i link', async () => {
    const s = utworz(RyczaltJpk);
    s.http.expectOne(`${url}/metadane-generowania`).flush(meta);
    await s.ustal();
    s.kliknij('Generuj');
    await s.ustal();
    const post = s.http.expectOne(url);
    expect(post.request.headers.has('Idempotency-Key')).toBe(true);
    expect(post.request.body.rok).toBe(String(ROK - 1));
    post.flush({ plik: { id: 'p1' }, ostrzezenia: ['Zostały szkice'] });
    await s.ustal();
    expect(s.el.querySelector('a[href="/kpir/jpk/p1"]')).toBeTruthy();
    expect(s.el.textContent).toContain('Zostały szkice');
  });

  it('pokazuje błąd serwera przy otwartych miesiącach i przy braku metadanych', async () => {
    const s = utworz(RyczaltJpk);
    s.http.expectOne(`${url}/metadane-generowania`).flush(meta);
    await s.ustal();
    s.kliknij('Generuj');
    await s.ustal();
    s.http
      .expectOne(url)
      .flush(
        { status: 422, code: 'ryczalt.jpk_okres_otwarty', detail: 'Otwarte miesiące: 12.' },
        { status: 422, statusText: 'Unprocessable' },
      );
    await s.ustal();
    expect(s.el.textContent).toContain('Otwarte miesiące: 12.');
    expect(s.el.querySelector('[role=status]')).toBeNull();

    TestBed.resetTestingModule();
    const t = utworz(RyczaltJpk);
    t.http
      .expectOne(`${url}/metadane-generowania`)
      .flush({ detail: 'Brak uprawnienia.' }, { status: 403, statusText: 'Forbidden' });
    await t.ustal();
    expect(t.el.querySelector('[role=alert]')).toBeTruthy();
  });
});
