import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Type } from '@angular/core';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { VatEwidencja } from './vat-ewidencja';
import {
  LimitZwolnieniaVat,
  RozliczenieVat,
  ZapisVat,
  etykietaStatusuRozliczenia,
  komunikatLimitu,
  komunikatOczekiwania,
  komunikatOstrzezeniaVat,
} from './vat-modele';
import { VatJpk, wartosciJpkV7, zlecenieJpkV7 } from './vat-jpk';
import { VatOznaczenia } from './vat-oznaczenia';
import { VatRozliczenia } from './vat-rozliczenia';
import { VatRozliczenieEkran } from './vat-rozliczenie';
import { VatUe } from './vat-ue';
import { VatUeInformacja } from './vat-ue-informacja';
import { VatZapis } from './vat-zapis';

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

/** Dokończenie obietnic po odpowiedzi HTTP i odświeżenie widoku. */
async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

const ZAPIS: ZapisVat = {
  id: 'z1',
  rejestr: 'Zakup',
  rodzaj: 'Dokument',
  status: 'Oczekujacy',
  dokumentId: 'd1',
  dokumentTyp: 'FZ',
  numer: 'FZ 1',
  dataWystawienia: '2026-11-10',
  dataVat: '2026-11-10',
  miesiac: null,
  powodOczekiwania: 'zaplata',
  uzasadnienie: null,
  kontrahent: { nazwa: 'Dostawca', nip: '123' },
  stawki: [
    { stawka: '23', netto: '100.00', vat: '23.00', odliczenie: '11.50', srodkiTrwale: true },
  ],
  nettoRazem: '100.00',
  vatRazem: '23.00',
  kwotaPodatku: '11.50',
  rozliczony: false,
  oznaczenia: { dowod: null, typDokumentu: null, kody: { TP: true } },
};

const ROZLICZENIE: RozliczenieVat = {
  okres: '2026-11',
  nazwa: '2026-11',
  status: 'Robocze',
  wersja: 0,
  stawki: [{ stawka: '23', podstawa: '1000', podatek: '230' }],
  zakupy: {
    nettoSrodkiTrwale: '2000',
    vatSrodkiTrwale: '460',
    nettoPozostale: '0',
    vatPozostale: '0',
  },
  liczbaZapisow: 3,
  liczbaOczekujacych: 1,
  ostrzezenia: ['vat.ostrzezenie.oczekujace'],
  wersje: [],
  vatNalezny: '230.00',
  zPrzeniesienia: '0.00',
  doZwrotu: '0.00',
};

const LIMIT: LimitZwolnieniaVat = {
  rok: 2026,
  limit: '240000.00',
  proporcjonalny: true,
  sprzedaz: '200000.00',
  wykorzystanieProc: '83.33',
  poziom: 'ostrzezenie',
  dataPrzekroczenia: null,
  numerPrzekroczenia: null,
  sprzedazPoprzedniegoRoku: '0.00',
  czynnyPodatnik: false,
};

const zapytaj = vi.fn();

function utworz<T>(komponent: Type<T>, parametr: string | null = null) {
  zapytaj.mockReset().mockResolvedValue(true);
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: Potwierdzenie, useValue: { zapytaj } },
      {
        provide: ActivatedRoute,
        useValue: {
          snapshot: { paramMap: { get: () => parametr }, queryParamMap: { get: () => null } },
          paramMap: of({ get: () => parametr }),
          queryParamMap: of({ get: () => null, keys: [] }),
        },
      },
    ],
  });
  const http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(komponent);
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  const kliknij = (tekst: string) => {
    const b = [...el.querySelectorAll('button')].find((x) => x.textContent?.includes(tekst));
    expect(b, tekst).toBeTruthy();
    b!.click();
  };
  return { fixture, http, el, kliknij };
}

describe('VatZapis', () => {
  const akcja = (enabled: boolean, disabledReason: string | null = null) => ({
    id: 'ujmij',
    label: 'Okres ujęcia',
    method: 'POST',
    href: '',
    enabled,
    disabledReason,
  });

  it('pokazuje powód oczekiwania, zapisuje datę i odświeża zapis', async () => {
    const s = utworz(VatZapis, 'z1');
    s.http.expectOne('/api/v1/vat/zapisy/z1').flush({ data: ZAPIS, _actions: [akcja(true)] });
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/vat/zapisy/metadane-formularza')
      .flush({ pola: [pole('data', 'date'), pole('miesiac')] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Czeka na zapłatę');
    expect(s.el.querySelector('a[href="/zakupy/d1"]')).toBeTruthy();
    expect(s.el.textContent).toContain('11.50');

    s.kliknij('Zapisz');
    s.http
      .expectOne('/api/v1/vat/zapisy/z1/ujecie')
      .flush(
        { title: 'Popraw dane', errors: { data: ['Podaj datę.'] } },
        { status: 400, statusText: 'x' },
      );
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Podaj datę.');

    // Zmiana wartości zdejmuje błąd serwera i pozwala wysłać ponownie.
    const miesiac = [...s.el.querySelectorAll('input')].at(-1)!;
    miesiac.value = '2026-12';
    miesiac.dispatchEvent(new Event('input'));
    const data = s.el.querySelector('input')!;
    data.value = '2026-12-01';
    data.dispatchEvent(new Event('input'));

    s.kliknij('Zapisz');
    s.http.expectOne('/api/v1/vat/zapisy/z1/ujecie').flush({});
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/vat/zapisy/z1').flush({
      data: { ...ZAPIS, status: 'Ujety', powodOczekiwania: null, miesiac: '2026-12' },
      _actions: [akcja(true)],
    });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('2026-12');
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Zapisano');
    s.http.verify();
  });

  it('rozliczony zapis pokazuje powód blokady zamiast formularza', async () => {
    const s = utworz(VatZapis, 'z1');
    s.http
      .expectOne('/api/v1/vat/zapisy/z1')
      .flush({ data: { ...ZAPIS, rozliczony: true }, _actions: [akcja(false, 'Rozliczony')] });
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/vat/zapisy/metadane-formularza').flush({ pola: [pole('data')] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Rozliczony');
    expect(s.el.querySelector('mkp-dynamic-form')).toBeNull();
  });
});

describe('VatOznaczenia', () => {
  const zapis = (id: string, kody: string[]) => ({
    id,
    numer: `FV/${id}`,
    dataVat: '2026-10-05',
    kontrahent: 'Klient SA',
    netto: '100.00',
    typDokumentu: null,
    kody,
  });
  const KODY = [{ kod: 'GTU_12', etykieta: 'GTU_12 — usługi niematerialne' }];

  it('dodaje kod zaznaczonym zapisom, odświeża listę i pokazuje powód odmowy', async () => {
    const s = utworz(VatOznaczenia);
    const lista = () => s.http.expectOne((r) => r.url.startsWith('/api/v1/vat/oznaczenia/'));
    lista().flush({ kody: KODY, zapisy: [zapis('1', ['TP']), zapis('2', [])] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('TP');
    const przycisk = [...s.el.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Dodaj kod'),
    )!;
    expect(przycisk.disabled).toBe(true);

    const pola = [...s.el.querySelectorAll<HTMLInputElement>('input[type=checkbox]')];
    pola[0]!.click();
    await ustal(s.fixture);
    pola[2]!.click();
    (s.fixture.componentInstance as unknown as { kod: { set(k: string): void } }).kod.set('GTU_12');
    await ustal(s.fixture);
    s.kliknij('Dodaj kod');
    const z = s.http.expectOne('/api/v1/vat/oznaczenia');
    expect(z.request.body).toEqual({ zapisy: ['1'], kod: 'GTU_12', zaznacz: true });
    z.flush({ zmieniono: 1 });
    await ustal(s.fixture);
    lista().flush({ kody: KODY, zapisy: [zapis('1', ['GTU_12', 'TP']), zapis('2', [])] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('GTU_12, TP');
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Zmieniono zapisów: 1.');

    s.el.querySelectorAll<HTMLInputElement>('input[type=checkbox]')[1]!.click();
    await ustal(s.fixture);
    s.kliknij('Usuń kod');
    s.http
      .expectOne('/api/v1/vat/oznaczenia')
      .flush(
        { title: 'Złe oznaczenia', errors: { zapisy: ['FV/1: nie można'] } },
        { status: 400, statusText: 'x' },
      );
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('FV/1: nie można');
  });
});

describe('Oznaczenia JPK zapisu', () => {
  const akcja = { id: 'oznacz', label: 'Oznaczenia JPK', method: 'PUT', href: '', enabled: true };

  it('zapisuje oznaczenia także dla rozliczonego zapisu', async () => {
    const s = utworz(VatZapis, 'z1');
    const odpowiedz = { data: { ...ZAPIS, rozliczony: true }, _actions: [akcja] };
    s.http.expectOne('/api/v1/vat/zapisy/z1').flush(odpowiedz);
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/vat/zapisy/metadane-formularza').flush({ pola: [] });
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/vat/zapisy/z1/oznaczenia/metadane')
      .flush({ pola: [pole('kody.GTU_12', 'boolean'), pole('kody.TP', 'boolean')] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('(środki trwałe)');

    s.kliknij('Zapisz');
    const z = s.http.expectOne('/api/v1/vat/zapisy/z1/oznaczenia');
    expect(z.request.method).toBe('PUT');
    expect(z.request.body.kody.TP).toBe(true);
    expect(z.request.body.kody.GTU_12).toBeFalsy();
    z.flush({ title: 'Złe oznaczenia' }, { status: 400, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Złe oznaczenia');

    s.kliknij('Zapisz');
    s.http.expectOne('/api/v1/vat/zapisy/z1/oznaczenia').flush({});
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/vat/zapisy/z1').flush(odpowiedz);
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/vat/zapisy/z1/oznaczenia/metadane').flush({ pola: [] });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Zapisano oznaczenia');
  });
});

describe('VatJpk', () => {
  const lista = { columns: [], filters: [], sorts: [] };

  it('domyślnie poprzedni miesiąc, a zakres tylko w korekcie', () => {
    expect(wartosciJpkV7(new Date(2027, 0, 5))['miesiac']).toBe('2026-12');
    expect(zlecenieJpkV7({ celZlozenia: '1', czesc: 'ewidencja' })['czesc']).toBeNull();
    expect(zlecenieJpkV7({ celZlozenia: '2', czesc: 'ewidencja' })['czesc']).toBe('ewidencja');
  });

  it('generuje plik, pokazuje ostrzeżenia i link, a błąd serwera przy polu', async () => {
    const s = utworz(VatJpk);
    s.http
      .expectOne('/api/v1/jpk/v7/metadane-generowania')
      .flush({ pola: [pole('miesiac'), pole('celZlozenia')], danePodatnikaZProfilu: false });
    s.http.expectOne('/api/v1/kpir/jpk/metadane-listy').flush(lista);
    await ustal(s.fixture);
    expect(s.el.querySelector('a[href="/firma"]')).toBeTruthy();

    s.kliknij('Generuj');
    const z = s.http.expectOne('/api/v1/jpk/v7');
    expect(z.request.headers.has('Idempotency-Key')).toBe(true);
    z.flush({ title: 'Najpierw zatwierdź rozliczenie' }, { status: 422, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Najpierw zatwierdź rozliczenie');

    s.kliknij('Generuj');
    s.http
      .expectOne('/api/v1/jpk/v7')
      .flush({ plik: { id: 'p1' }, ostrzezenia: ['Są zapisy oczekujące'] });
    await ustal(s.fixture);
    expect(s.el.querySelector('a[href="/kpir/jpk/p1"]')).toBeTruthy();
    expect(s.el.textContent).toContain('Są zapisy oczekujące');
  });
});

describe('VatRozliczenieEkran', () => {
  async function wczytaj(editable = true) {
    const s = utworz(VatRozliczenieEkran, '2026-11');
    s.http.expectOne('/api/v1/vat/rozliczenia/2026-11').flush(ROZLICZENIE);
    await ustal(s.fixture);
    s.http
      .expectOne((r) => r.url === '/api/v1/vat/rozliczenia/metadane-formularza')
      .flush({ pola: [pole('vatNalezny', 'money', false), pole('doZwrotu', 'money', editable)] });
    await ustal(s.fixture);
    return s;
  }

  it('po zatwierdzeniu proponuje wpisanie brakującej wpłaty', async () => {
    const s = utworz(VatRozliczenieEkran, '2026-11');
    s.http
      .expectOne('/api/v1/vat/rozliczenia/2026-11')
      .flush({ ...ROZLICZENIE, wersja: 1, zaplacono: '200.00', pozostaloDoZaplaty: '30.00' });
    await ustal(s.fixture);
    s.http
      .expectOne((r) => r.url === '/api/v1/vat/rozliczenia/metadane-formularza')
      .flush({ pola: [] });
    await ustal(s.fixture);
    const link = s.el.querySelector('a[href^="/vat/wplaty?"]');
    expect(link?.getAttribute('href')).toBe('/vat/wplaty?okres=2026-11&kwota=30.00');
  });

  it('przelicza bez pytania, a zatwierdza po zgodzie z liczbą widzianych zapisów', async () => {
    const s = await wczytaj();
    expect(s.el.textContent).toContain('Robocze');
    expect(s.el.textContent).toContain('460');
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('czekające');

    s.kliknij('Przelicz');
    const p = s.http.expectOne('/api/v1/vat/rozliczenia/2026-11/przelicz');
    expect(p.request.body.liczbaZapisow).toBeNull();
    p.flush(ROZLICZENIE);
    await ustal(s.fixture);
    expect(zapytaj).not.toHaveBeenCalled();

    s.kliknij('Zatwierdź rozliczenie');
    await ustal(s.fixture);
    const z = s.http.expectOne('/api/v1/vat/rozliczenia/2026-11/zatwierdz');
    expect(z.request.body.liczbaZapisow).toBe(3);
    z.flush({
      ...ROZLICZENIE,
      status: 'Zatwierdzone',
      wersja: 1,
      wersje: [
        {
          wersja: 1,
          zatwierdzonoO: '2026-12-20T10:00:00Z',
          vatNalezny: '230',
          vatNaliczony: '0',
          doWplaty: '230',
          doZwrotu: '0',
          doPrzeniesienia: '0',
          uzasadnienie: null,
        },
      ],
    });
    await ustal(s.fixture);
    s.http
      .expectOne((r) => r.url === '/api/v1/vat/rozliczenia/metadane-formularza')
      .flush({ pola: [pole('doZwrotu', 'money')] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Historia rozliczenia');
    expect(s.el.textContent).toContain('Zatwierdź korektę');
  });

  it('brak zgody niczego nie wysyła, a błąd serwera jest widoczny', async () => {
    const s = await wczytaj();
    zapytaj.mockResolvedValue(false);
    s.kliknij('Zatwierdź rozliczenie');
    await ustal(s.fixture);
    s.http.verify();
    zapytaj.mockResolvedValue(true);
    s.kliknij('Zatwierdź rozliczenie');
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/vat/rozliczenia/2026-11/zatwierdz')
      .flush({ title: 'Okres jeszcze się nie skończył.' }, { status: 422, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('nie skończył');
  });

  it('bez uprawnień nie ma przycisków', async () => {
    const s = await wczytaj(false);
    expect(s.el.textContent).not.toContain('Zatwierdź');
  });
});

describe('VatUeInformacja', () => {
  const URL_UE = '/api/v1/vat/ue/2026-11';
  const POZYCJA = { sekcja: 'Dostawy', kraj: 'DE', numer: '123456789', kwota: '300' };
  const ROBOCZA = {
    miesiac: '2026-11',
    termin: '2026-12-28',
    status: 'Robocze',
    wersja: 0,
    razem: '300',
    pozycje: [POZYCJA],
    zmiany: [],
    bezNumeru: ['FV/9'],
    niepotwierdzoneVies: ['DE123456789'],
    ostrzezenia: [
      'vat.ostrzezenie.ue_brak_numeru',
      'vat.ostrzezenie.ue_dowody',
      'vat.ostrzezenie.ue_vies',
      'vat.ostrzezenie.ue_zwolniony',
      'vat.ostrzezenie.ue_niezarejestrowana',
    ],
    wersje: [],
  };
  const WERSJA = {
    wersja: 1,
    formularz: 'VAT-UE',
    zatwierdzonoO: '2026-12-20T10:00:00Z',
    razem: '300',
    uzasadnienie: null,
  };

  async function wczytaj(dane: object = ROBOCZA, editable = true) {
    const s = utworz(VatUeInformacja, '2026-11');
    s.http.expectOne(URL_UE).flush(dane);
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/vat/ue/metadane-formularza')
      .flush({ pola: [pole('uzasadnienie', 'text', editable)] });
    await ustal(s.fixture);
    return s;
  }

  it('pokazuje pozycje i braki, zatwierdza z widzianą sumą i pobiera plik', async () => {
    const s = await wczytaj();
    expect(s.el.querySelector('table')?.textContent).toContain('Dostawa towarów');
    expect(s.el.textContent).toContain('FV/9');
    expect(s.el.querySelectorAll('[role=note]').length).toBe(5);
    expect(s.el.textContent).toContain('z czasu zwolnienia z VAT');
    expect(s.el.textContent).toContain('DE123456789');
    s.kliknij('Zatwierdź informację');
    await ustal(s.fixture);
    const z = s.http.expectOne(`${URL_UE}/zatwierdz`);
    expect(z.request.body.razem).toBe('300');
    z.flush({ ...ROBOCZA, status: 'Zatwierdzone', wersja: 1, wersje: [WERSJA] });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('zatwierdzona');
    expect(s.el.textContent).not.toContain('Zatwierdź');

    const zapisz = vi.fn();
    (s.fixture.componentInstance as unknown as { zapiszPlik: unknown }).zapiszPlik = zapisz;
    s.kliknij('Pobierz XML');
    s.http
      .expectOne((r) => r.url === `${URL_UE}/plik` && r.params.get('wersja') === '1')
      .flush(new Blob(['x']));
    await ustal(s.fixture);
    expect(zapisz).toHaveBeenCalledWith(expect.anything(), 'VAT-UE_2026-11.xml');
  });

  it('korekta pokazuje, co było i jest, a błąd serwera jest widoczny', async () => {
    const s = await wczytaj({
      ...ROBOCZA,
      status: 'WymagaKorekty',
      wersja: 1,
      wersje: [WERSJA],
      zmiany: [
        { bylo: POZYCJA, jest: { ...POZYCJA, kwota: '250' } },
        { bylo: null, jest: { ...POZYCJA, sekcja: 'Uslugi' } },
        { bylo: { ...POZYCJA, sekcja: 'Nabycia' }, jest: null },
      ],
    });
    expect(s.el.textContent).toContain('250');
    zapytaj.mockResolvedValue(false);
    s.kliknij('Zatwierdź korektę');
    await ustal(s.fixture);
    s.http.verify();
    zapytaj.mockResolvedValue(true);
    s.kliknij('Zatwierdź korektę');
    await ustal(s.fixture);
    s.http
      .expectOne(`${URL_UE}/zatwierdz`)
      .flush({ title: 'Ewidencja zmieniła się.' }, { status: 409, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('w międzyczasie');
  });

  it('bez uprawnień i bez transakcji nie ma czego zatwierdzać', async () => {
    const s = await wczytaj({ ...ROBOCZA, pozycje: [], bezNumeru: [], ostrzezenia: [] }, false);
    expect(s.el.textContent).toContain('nie ma transakcji');
    expect(s.el.textContent).not.toContain('Zatwierdź');
  });

  it('lista ma układ i metadane z serwera', async () => {
    const s = utworz(VatUe);
    s.http
      .match((r) => r.url === '/api/v1/vat/ue/metadane-listy')
      .forEach((r) => r.flush({ columns: [], filters: [], sorts: [] }));
    await ustal(s.fixture);
    expect(s.el.querySelector('h1')?.textContent).toContain('VAT-UE');
  });
});

describe('Listy VAT', () => {
  const META = { columns: [], filters: [], sorts: [] };

  function oproznijListe(http: HttpTestingController) {
    http.match((r) => r.url.endsWith('/metadane-listy')).forEach((r) => r.flush(META));
  }

  it('uzupełnia ewidencję i podaje liczbę dopisanych dokumentów', async () => {
    const s = utworz(VatEwidencja);
    oproznijListe(s.http);
    await ustal(s.fixture);
    s.kliknij('Uzupełnij ewidencję');
    const z = s.http.expectOne('/api/v1/vat/zapisy/uzupelnij');
    expect(z.request.body.od).toMatch(/^\d{4}-01-01$/);
    z.flush({ dodano: 4, pominieto: 0, obcieto: true });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('4');

    s.kliknij('Uzupełnij ewidencję');
    s.http
      .expectOne('/api/v1/vat/zapisy/uzupelnij')
      .flush(
        { title: 'Popraw dane', errors: { do: ['Zakres dat: najwyżej rok.'] } },
        { status: 400, statusText: 'x' },
      );
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('najwyżej rok');
  });

  it('pokazuje limit zwolnienia tylko firmie, która nie jest czynnym podatnikiem', async () => {
    const s = utworz(VatRozliczenia);
    s.http.expectOne('/api/v1/vat/limit-zwolnienia').flush(LIMIT);
    await ustal(s.fixture);
    expect(s.el.querySelector('.limit')?.textContent).toContain('83.33');
    TestBed.resetTestingModule();
    const c = utworz(VatRozliczenia);
    c.http.expectOne('/api/v1/vat/limit-zwolnienia').flush({ ...LIMIT, czynnyPodatnik: true });
    await ustal(c.fixture);
    expect(c.el.querySelector('.limit')).toBeNull();
  });

  it('opisuje stany po polsku, a nieznane kody zostawia bez zmian', () => {
    expect(
      ['Robocze', 'Zatwierdzone', 'WymagaKorekty', 'x'].map(etykietaStatusuRozliczenia),
    ).toEqual(['Robocze', 'Zatwierdzone', 'Wymaga korekty', 'x']);
    expect(komunikatOczekiwania('potwierdzenie_korekty')).toContain('korekty');
    expect(komunikatOczekiwania('dowody_wdt')).toContain('UE');
    expect(komunikatOczekiwania('dowody_wywozu')).toContain('poza UE');
    expect(komunikatOstrzezeniaVat('vat.ostrzezenie.stawka_krajowa')).toContain('krajowej');
    expect(komunikatOczekiwania('x')).toBe('x');
    expect(komunikatOstrzezeniaVat('vat.ostrzezenie.luka')).toContain('Poprzedni');
    expect(komunikatOstrzezeniaVat('vat.ostrzezenie.nadplata')).toContain('nadpłatę');
    expect(komunikatOstrzezeniaVat('vat.ostrzezenie.wplata_inny_okres')).toContain('kwartał');
    expect(komunikatOstrzezeniaVat('vat.ostrzezenie.status_vat')).toContain('czynnym');
    expect(komunikatOstrzezeniaVat('x')).toBe('x');
    const po = { ...LIMIT, poziom: 'przekroczony' };
    expect(komunikatLimitu(po)).toContain('poprzedniego roku');
    expect(
      komunikatLimitu({ ...po, dataPrzekroczenia: '2026-11-10', numerPrzekroczenia: 'FV/2' }),
    ).toContain('FV/2');
  });
});
