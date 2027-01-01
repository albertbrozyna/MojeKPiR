import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { FakturaEkran } from './faktura';
import {
  daneFaktury,
  etykietaStatusuFaktury,
  etykietaStawki,
  komunikatOstrzezenia,
  tytulDokumentu,
  wartosciFaktury,
  wartosciNowejFaktury,
  type Faktura,
} from './faktura-formularz';
import { FakturyLista } from './faktury-lista';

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

const ID = '33333333-3333-3333-3333-333333333333';

const FAKTURA: Faktura = {
  id: ID,
  typDokumentu: 'FV',
  status: 'Wystawiona',
  numer: 'FV/1/12/2026',
  dataWystawienia: '2026-12-18',
  dataSprzedazy: '2026-12-15',
  sprzedawca: null,
  nabywca: { nazwa: 'Klient', nip: null, kodKraju: 'PL', adresL1: 'Ul 1', adresL2: null },
  kontrahentId: null,
  metodaLiczenia: 'OdNetto',
  metodaSumowaniaVat: 'OdSumyStawki',
  pozycje: [{ lp: 1, nazwa: 'Usługa', ilosc: '1', cenaJednostkowa: '100', stawkaVat: '23' }],
  podsumowanie: [{ stawkaVat: '23', netto: '100.00', vat: '23.00', brutto: '123.00' }],
  nettoRazem: '100.00',
  vatRazem: '23.00',
  bruttoRazem: '123.00',
  ostrzezenia: ['faktura.ostrzezenie.termin_wystawienia'],
  podstawaZwolnienia: null,
};

describe('FakturaEkran', () => {
  function utworz(id: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { paramMap: { get: () => id }, queryParamMap: { get: () => null } },
            paramMap: of({ get: () => id }),
          },
        },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(FakturaEkran);
    fixture.detectChanges();
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('nowa faktura: metadane nagłówka i pozycji, jedna pusta pozycja, przyciski zapisu', async () => {
    const { fixture, http, el } = utworz(null);
    http
      .expectOne((r) => r.url === '/api/v1/faktury/metadane-formularza')
      .flush({ pola: [pole('dataWystawienia', 'date')], polaPozycji: [pole('nazwa')] });
    await fixture.whenStable();
    fixture.detectChanges();
    http.match((r) => r.url === '/api/v1/rozrachunki').forEach((r) => r.flush({ items: [] }));
    http.verify();
    expect(el.querySelector('h1')?.textContent).toContain('Nowa faktura');
    expect(el.querySelectorAll('section.pozycja').length).toBe(1);
    expect(el.textContent).toContain('Zapisz szkic');
    expect(el.textContent).toContain('Przelicz');
  });

  it('wystawiona faktura: tylko odczyt, sumy per stawka, ostrzeżenia i zablokowana akcja z powodem', async () => {
    const { fixture, http, el } = utworz(ID);
    http.expectOne(`/api/v1/faktury/${ID}`).flush({
      data: FAKTURA,
      _actions: [
        {
          id: 'edytuj',
          label: 'Edytuj',
          method: 'PUT',
          href: '',
          enabled: false,
          disabledReason: 'x',
        },
        {
          id: 'wystaw',
          label: 'Wystaw',
          method: 'POST',
          href: '',
          enabled: false,
          disabledReason: 'Już wystawiona',
        },
      ],
    });
    await fixture.whenStable();
    http
      .expectOne(
        (r) => r.url === '/api/v1/faktury/metadane-formularza' && r.params.get('id') === ID,
      )
      .flush({ pola: [pole('dataWystawienia', 'date')], polaPozycji: [pole('nazwa')] });
    await fixture.whenStable();
    http.expectOne(`/api/v1/faktury/${ID}/korekty`).flush([
      {
        id: 'k1',
        nrKorekty: 1,
        status: 'Wystawiona',
        numer: 'KOR/1/2026',
        dataWystawienia: '2026-12-20',
        bruttoRazem: '-49.20',
      },
    ]);
    await fixture.whenStable();
    fixture.detectChanges();
    http.match((r) => r.url === '/api/v1/rozrachunki').forEach((r) => r.flush({ items: [] }));
    http.verify();
    expect(el.textContent).toContain('KOR/1/2026');
    expect(el.querySelector('h1')?.textContent).toContain('FV/1/12/2026');
    expect(el.textContent).toContain('Wystawiona');
    expect(el.querySelector('table.sumy')?.textContent).toContain('123,00');
    expect(el.textContent).toContain('23%');
    expect(el.textContent).toContain('art. 106i');
    expect(el.textContent).not.toContain('Zapisz szkic');
    expect(el.textContent).toContain('Już wystawiona');
  });

  it('korekta: stan przed, różnica, własny układ i link do faktury pierwotnej', async () => {
    const { fixture, http, el } = utworz(ID);
    http.expectOne(`/api/v1/faktury/${ID}`).flush({
      data: {
        ...FAKTURA,
        typDokumentu: 'FVK',
        status: 'Szkic',
        numer: null,
        bruttoRazem: '-49.20',
        korekta: {
          korygowanaFakturaId: 'f0',
          nrKorekty: 1,
          korygowanyNumer: 'FV/9/2026',
          korygowanaDataWystawienia: '2026-12-01',
          przyczynaKod: 'opust',
          charakter: 'Nastepcza',
          przyczynaOpis: null,
          nabywcaPrzed: null,
          pozycjePrzed: [
            {
              lp: 1,
              nazwa: 'Stara',
              ilosc: '2',
              cenaJednostkowa: '100',
              stawkaVat: '23',
              wartosc: '200',
            },
          ],
          bruttoPrzed: '246.00',
          bruttoPo: '196.80',
        },
      },
      _actions: [],
    });
    await fixture.whenStable();
    http
      .expectOne((r) => r.url === '/api/v1/faktury/metadane-formularza')
      .flush({ pola: [pole('przyczynaKorektyKod')], polaPozycji: [pole('nazwa')] });
    await fixture.whenStable();
    fixture.detectChanges();
    http.match((r) => r.url === '/api/v1/rozrachunki').forEach((r) => r.flush({ items: [] }));
    http.verify();
    expect(el.querySelector('h1')?.textContent).toContain('Faktura korygująca');
    expect(el.querySelector('a[href="/faktury/f0"]')?.textContent).toContain('FV/9/2026');
    expect(el.textContent).toContain('Przed korektą');
    expect(el.textContent).toContain('196,80');
    expect(el.textContent).toContain('-49,20');
  });

  it('faktura końcowa: zaliczki, dokumenty zamówienia i akcja tworząca szkic', async () => {
    const { fixture, http, el } = utworz(ID);
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    http.expectOne(`/api/v1/faktury/${ID}`).flush({
      data: {
        ...FAKTURA,
        rodzaj: 'Zaliczkowa',
        status: 'Wystawiona',
        zamowienie: {
          kwotaZaliczki: '200',
          zaliczki: [
            {
              numer: 'ZAL/1',
              dataWystawienia: '2026-12-01',
              netto: '243.90',
              vat: '56.10',
              brutto: '300',
            },
          ],
          wartoscBrutto: '1230.00',
          pozostaloBrutto: '730.00',
        },
      },
      _actions: [
        {
          id: 'rozlicz',
          label: 'Faktura końcowa',
          method: 'POST',
          href: `/api/v1/faktury/${ID}/rozliczenie`,
          enabled: true,
          disabledReason: null,
        },
      ],
    });
    await fixture.whenStable();
    http
      .expectOne((r) => r.url === '/api/v1/faktury/metadane-formularza')
      .flush({ pola: [pole('kwotaZaliczki')], polaPozycji: [pole('nazwa')] });
    await fixture.whenStable();
    http.expectOne(`/api/v1/faktury/${ID}/korekty`).flush([]);
    await fixture.whenStable();
    const skrot = { status: 'Wystawiona', dataWystawienia: '2026-12-01', bruttoRazem: '300' };
    http.expectOne(`/api/v1/faktury/${ID}/zamowienie`).flush([
      { ...skrot, id: 'z1', nrWZamowieniu: 1, rodzaj: 'Zaliczkowa', numer: 'ZAL/1' },
      { ...skrot, id: ID, nrWZamowieniu: 2, rodzaj: 'Zaliczkowa', numer: 'ZAL/2' },
    ]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('h1')?.textContent).toContain('Faktura zaliczkowa');
    expect(el.textContent).toContain('730,00');
    expect(el.querySelector('a[href="/faktury/z1"]')?.textContent).toContain('ZAL/1');

    Array.from(el.querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Faktura końcowa'))!
      .click();
    http.expectOne(`/api/v1/faktury/${ID}/rozliczenie`).flush({ id: 'n1' });
    await fixture.whenStable();
    expect(nawiguj).toHaveBeenCalledWith(['/faktury', 'n1']);
    http.match((r) => r.url === '/api/v1/rozrachunki').forEach((r) => r.flush({ items: [] }));
    http.verify();
  });

  it('lista: metadane listy i edytor układu', () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const fixture = TestBed.createComponent(FakturyLista);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Faktury sprzedaży');
    expect(el.querySelector('mkp-dostosuj-widok')).not.toBeNull();
  });
});

describe('faktura-formularz', () => {
  it('kurs ręczny wraca do formularza, a kurs NBP nie', () => {
    const kurs = { kurs: '4.3', dataTabeli: null, numerTabeli: null, uzasadnienie: 'umowa' };
    expect(wartosciFaktury({ ...FAKTURA, kurs: { ...kurs, zrodlo: 'Reczny' } })).toEqual(
      expect.objectContaining({ kursReczny: '4.3', kursUzasadnienie: 'umowa' }),
    );
    expect(wartosciFaktury({ ...FAKTURA, kurs: { ...kurs, zrodlo: 'NBP' } })).toEqual(
      expect.objectContaining({ kursReczny: null }),
    );
    expect(komunikatOstrzezenia('faktura.ostrzezenie.brak_kursu')).toContain('kursu');
  });

  it('wartości i payload', () => {
    expect(wartosciNowejFaktury('2026-12-18')).toEqual(
      expect.objectContaining({ dataWystawienia: '2026-12-18', metodaLiczenia: 'OdNetto' }),
    );
    expect(wartosciFaktury({ ...FAKTURA, podstawaZwolnienia: 'art. 113 ust. 1' })).toEqual(
      expect.objectContaining({ pozycje: undefined, podstawaZwolnieniaPrzepis: 'art. 113 ust. 1' }),
    );
    expect(daneFaktury({ a: 1 }, [{ nazwa: 'x' }])).toEqual({ a: 1, pozycje: [{ nazwa: 'x' }] });
  });

  it('etykiety statusu, stawek i ostrzeżeń', () => {
    expect(etykietaStatusuFaktury('Szkic')).toBe('Szkic');
    expect(etykietaStatusuFaktury('Wystawiona')).toBe('Wystawiona');
    expect(etykietaStawki('8')).toBe('8%');
    expect(etykietaStawki('zw')).toBe('zw');
    expect(['wdt', 'eksport', 'np-ue', 'np'].map(etykietaStawki)).toEqual([
      '0% WDT',
      '0% eksport',
      'np. (UE)',
      'np.',
    ]);
    for (const s of ['wnt', 'import-uslug-ue', 'import-uslug', 'dostawa-nabywca']) {
      expect(etykietaStawki(s)).not.toContain('-');
    }
    expect(komunikatOstrzezenia('faktura.ostrzezenie.vat_ue')).toContain('VIES');
    expect(komunikatOstrzezenia('faktura.ostrzezenie.vies_niepotwierdzony')).toContain('VIES nie');
    expect(komunikatOstrzezenia('faktura.ostrzezenie.vat_ue_niezarejestrowana')).toContain(
      'art. 97',
    );
    expect(komunikatOstrzezenia('faktura.ostrzezenie.wdt_zwolniony')).toContain('art. 13');
    expect(komunikatOstrzezenia('faktura.ostrzezenie.dowody')).toContain('dowodów');
    expect(komunikatOstrzezenia('faktura.ostrzezenie.za_wczesnie')).toContain('60');
    expect(komunikatOstrzezenia('faktura.ostrzezenie.mpp_do_sprawdzenia')).toContain('MPP');
    expect(komunikatOstrzezenia('faktura.ostrzezenie.zaliczka_calosc')).toContain('Zaliczki');
    expect(tytulDokumentu({ rodzaj: 'Proforma' })).toBe('Proforma');
    expect(tytulDokumentu({ rodzaj: 'Koncowa' })).toBe('Faktura końcowa');
    expect(tytulDokumentu({ rodzaj: 'Zaliczkowa', korekta: {} })).toBe('Faktura korygująca');
    expect(komunikatOstrzezenia('inny')).toBe('inny');
  });
});
