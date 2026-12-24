import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Parowanie } from './parowanie';
import { Propozycja, TransakcjaParowania, procent } from './parowanie-modele';
import { ParowanieUstawienia } from './parowanie-ustawienia';
import { TransakcjaEkran } from './transakcja';

const URL_T = '/api/v1/wyciagi/transakcje/t1';
const POLE = {
  required: false,
  visible: true,
  visibleWhen: null,
  requiredWhen: null,
  editable: true,
  sectionKey: 'Dopasowanie',
  section: 'Dopasowanie',
  order: 10,
};
const META = {
  pola: [
    {
      ...POLE,
      name: 'cel',
      type: 'enum',
      label: 'Czego dotyczy przelew',
      options: [
        { value: 'rozrachunki', label: 'Faktury' },
        { value: 'zus', label: 'Składki ZUS' },
      ],
    },
  ],
};
const DANE: TransakcjaParowania = {
  transakcja: {
    id: 't1',
    importId: 'i1',
    rachunekFirmyId: 'r1',
    lp: 1,
    dataKsiegowania: '2026-12-14',
    dataOperacji: null,
    kwota: '1230.00',
    waluta: 'PLN',
    kontrahentNazwa: 'Klient SA',
    kontrahentIbanMaskowany: 'PL**…5387',
    tytul: 'Zapłata za FV/12/2026',
    referencja: null,
    saldoPo: null,
    stan: 'Nowa',
    powodPominiecia: null,
  },
  dopasowanie: null,
};
const PROPOZYCJA: Propozycja = {
  klucz: 'k-abc',
  cel: 'rozrachunki',
  celNazwa: 'Faktury i inne rozrachunki',
  pewnosc: '0.9496',
  pewna: true,
  uzasadnienia: [
    {
      kod: 'numer_dokumentu',
      opis: 'Numer dokumentu w tytule',
      waga: '0.8',
      wartosc: 'FV/12/2026',
    },
  ],
  rozrachunki: [
    {
      id: 'f1',
      numer: 'FV/12/2026',
      kontrahentNazwa: 'Klient SA',
      termin: '2026-12-10',
      saldo: '1230.00',
      kwota: '1230.00',
    },
  ],
  okres: null,
  zapisId: null,
};
const akcja = (id: string, label: string, method: string, href: string, enabled: boolean) => ({
  id,
  label,
  method,
  href,
  enabled,
});
const AKCJE = [
  akcja('dopasuj', 'Dopasuj', 'POST', `${URL_T}/dopasuj`, true),
  akcja('ignoruj', 'Pomiń', 'POST', `${URL_T}/ignoruj`, true),
  akcja('cofnij', 'Cofnij dopasowanie', 'DELETE', `${URL_T}/dopasowanie`, false),
];
const AKCJE_PO = AKCJE.map((a) => ({ ...a, enabled: !a.enabled }));
const ROZRACHUNEK = {
  id: 'f1',
  numer: 'FV/12/2026',
  waluta: 'PLN',
  saldo: '1230.00',
  kontrahent: { id: 'k1', nazwa: 'Klient SA', nip: null },
};

function utworz<T>(typ: Type<T>) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ id: 't1' })) } },
    ],
  });
  const f: ComponentFixture<T> = TestBed.createComponent(typ);
  f.detectChanges();
  return { f, http: TestBed.inject(HttpTestingController), el: f.nativeElement as HTMLElement };
}

async function kliknij(f: ComponentFixture<unknown>, tekst: string): Promise<void> {
  const znajdz = () =>
    [...(f.nativeElement as HTMLElement).querySelectorAll('button')].find(
      (b) => b.textContent?.trim() === tekst,
    );
  await vi.waitFor(() => {
    f.detectChanges();
    expect(znajdz()?.disabled).toBe(false);
  });
  znajdz()!.click();
}

async function tekst(f: ComponentFixture<unknown>, szukany: string): Promise<void> {
  await vi.waitFor(() => {
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).textContent).toContain(szukany);
  });
}

/** Odpowiada na wczytanie przelewu czekającego na dopasowanie. */
async function wczytaj(http: HttpTestingController, metadane = true): Promise<void> {
  (await vi.waitFor(() => http.expectOne(URL_T))).flush({ data: DANE, _actions: AKCJE });
  (await vi.waitFor(() => http.expectOne(`${URL_T}/propozycje`))).flush([PROPOZYCJA]);
  const lista = http.expectOne((r) => r.url === '/api/v1/rozrachunki');
  expect(lista.request.params.get('rodzaj')).toBe('Naleznosc');
  lista.flush({
    items: [ROZRACHUNEK, { ...ROZRACHUNEK, id: 'e1', numer: 'EUR/1', waluta: 'EUR' }],
    nextCursor: null,
  });
  if (metadane) {
    http.expectOne('/api/v1/wyciagi/parowanie/metadane-formularza').flush(META);
  }
}

describe('dopasowanie przelewów', () => {
  it('procent nie zaokrągla w górę', () => {
    expect(procent('0.9496')).toBe('94%');
    expect(procent('0.29')).toBe('29%');
    expect(procent('0.999')).toBe('99%');
    expect(procent('1')).toBe('100%');
    expect(procent(null)).toBe('');
  });

  it('pokazuje propozycję z powodami i ją przyjmuje', async () => {
    const { f, http, el } = utworz(TransakcjaEkran);
    await wczytaj(http);
    await tekst(f, 'Numer dokumentu w tytule: FV/12/2026');
    expect(el.textContent).toContain('94%');
    expect(el.textContent).not.toContain('EUR/1');

    await kliknij(f, 'Przyjmij');
    const post = http.expectOne(`${URL_T}/akceptuj`);
    expect(post.request.body).toEqual({ klucz: 'k-abc' });
    post.flush({});
    const po = await vi.waitFor(() => http.expectOne(URL_T));
    po.flush({
      data: {
        transakcja: { ...DANE.transakcja, stan: 'Dopasowana' },
        dopasowanie: {
          id: 'd1',
          cel: 'rozrachunki',
          celNazwa: 'Faktury i inne rozrachunki',
          zapisId: 'p1',
          zapisUtworzony: true,
          okres: null,
          sposob: 'Propozycja',
          pewnosc: '0.9496',
          uzasadnienia: [],
          utworzonoO: '2026-12-20T10:00:00Z',
        },
      },
      _actions: AKCJE_PO,
    });
    await tekst(f, 'Cofnij dopasowanie');
    expect(el.querySelector('a[href="/platnosci/p1"]')).not.toBeNull();
    expect(el.textContent).not.toContain('Dopasowanie ręczne');
    http.verify();
  });

  it('dopasowuje ręcznie z kwotą częściową', async () => {
    const { f, http, el } = utworz(TransakcjaEkran);
    await wczytaj(http);
    await tekst(f, 'Rozrachunki, których dotyczy przelew');
    el.querySelector<HTMLInputElement>('fieldset input[type=checkbox]')!.click();
    await vi.waitFor(() => {
      f.detectChanges();
      expect(el.querySelector('input[name="kwota-f1"]')).not.toBeNull();
    });
    const kwota = el.querySelector<HTMLInputElement>('input[name="kwota-f1"]')!;
    kwota.value = '1 000,50';
    kwota.dispatchEvent(new Event('input'));
    await kliknij(f, 'Dopasuj');
    const post = await vi.waitFor(() => http.expectOne(`${URL_T}/dopasuj`));
    expect(post.request.body).toEqual({
      cel: 'rozrachunki',
      automatycznie: false,
      alokacje: [{ rozrachunekId: 'f1', kwota: '1000.50' }],
    });
    post.flush(
      { code: 'x', title: 'Kwota jest za duża.', status: 422 },
      { status: 422, statusText: 'x' },
    );
    await tekst(f, 'Kwota jest za duża.');
    http.verify();
  });

  it('pomija przelew z powodem', async () => {
    const { f, http, el } = utworz(TransakcjaEkran);
    await wczytaj(http);
    await tekst(f, 'Powód pominięcia');
    const powod = el.querySelector<HTMLInputElement>('input[name=powod]')!;
    powod.value = 'opłata bankowa';
    powod.dispatchEvent(new Event('input'));
    await vi.waitFor(() => {
      f.detectChanges();
      expect(powod.closest('form')!.querySelector('button')!.disabled).toBe(false);
    });
    powod.closest('form')!.dispatchEvent(new Event('submit'));
    const post = http.expectOne(`${URL_T}/ignoruj`);
    expect(post.request.body).toEqual({ powod: 'opłata bankowa' });
    post.flush({});
    await wczytaj(http, false);
    http.verify();
  });

  it('dopasowuje wszystkie pewne i odświeża listę', async () => {
    const { f, http } = utworz(Parowanie);
    const meta = {
      columns: [{ name: 'tytul', label: 'Tytuł', type: 'text', order: 1 }],
      filters: [],
      sorts: [],
    };
    http.expectOne('/api/v1/wyciagi/transakcje/metadane-listy').flush(meta);
    (await vi.waitFor(() => http.expectOne((r) => r.url === '/api/v1/wyciagi/transakcje'))).flush({
      items: [{ id: 't1', tytul: 'Zapłata' }],
      nextCursor: null,
    });
    await kliknij(f, 'Dopasuj wszystkie pewne');
    http
      .expectOne('/api/v1/wyciagi/parowanie/jednoznaczne')
      .flush({ sprawdzono: 3, dopasowano: 1 });
    await tekst(f, 'Sprawdzone przelewy: 3, dopasowane: 1.');
    http.expectOne('/api/v1/wyciagi/transakcje/metadane-listy').flush(meta);
  });

  it('zapisuje ustawienia z zagnieżdżonymi wagami', async () => {
    const { f, http } = utworz(ParowanieUstawienia);
    const url = '/api/v1/wyciagi/parowanie/ustawienia';
    http.expectOne(`${url}/metadane-formularza`).flush({
      pola: [
        { ...POLE, name: 'prog', type: 'decimal', label: 'Próg' },
        { ...POLE, name: 'wagi.kwota_dokladna', type: 'decimal', label: 'Kwota się zgadza' },
      ],
    });
    http.expectOne(url).flush({
      prog: '0.9',
      tolerancjaDni: 3,
      wagi: { kwota_dokladna: '0.6', numer_ksef: '0.95' },
    });
    await kliknij(f, 'Zapisz');
    const put = await vi.waitFor(() => http.expectOne(url));
    expect(put.request.method).toBe('PUT');
    // Pola ukryte układem zostają przy swoich wartościach, a nie wracają do domyślnych.
    expect(put.request.body).toEqual({
      prog: '0.9',
      tolerancjaDni: 3,
      wagi: { kwota_dokladna: '0.6', numer_ksef: '0.95' },
      rozpoznawanie: {},
    });
    put.flush({ prog: '0.9', wagi: { kwota_dokladna: '0.6' } });
    await tekst(f, 'Zapisano.');
    http.verify();
  });
});
