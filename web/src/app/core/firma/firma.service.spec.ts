import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FirmaService, WartosciStanu, normalizujKwote } from './firma.service';

const WARTOSCI: WartosciStanu = {
  przychodNarastajaco: '100.50',
  kosztyNarastajaco: '0',
  remanentPoczatkowy: '0',
  zaliczkiPitZaplacone: '0',
  nadwyzkaVatDoPrzeniesienia: '0',
  skladkiSpoleczneZaplacone: '0',
  skladkiZdrowotneZaplacone: '0',
  straty: [{ rok: 2023, kwota: '1000.00', odliczono: '0' }],
  uwagi: null,
};

describe('FirmaService', () => {
  let api: FirmaService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(FirmaService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('dodaje ulgę z datami jako tekstami', async () => {
    const p = api.dodajUlge('UlgaNaStart', '2026-01-01', null);
    const req = http.expectOne('/api/v1/firma/ulgi');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ rodzaj: 'UlgaNaStart', od: '2026-01-01', do: null });
    req.flush({});
    await p;
  });

  it('kończy ulgę przez POST zakoncz', async () => {
    const p = api.zakonczUlge('u1', '2026-06-30');
    const req = http.expectOne('/api/v1/firma/ulgi/u1/zakoncz');
    expect(req.request.body).toEqual({ do: '2026-06-30' });
    req.flush(null);
    await p;
  });

  it('pobierzStan zwraca null przy 404', async () => {
    const p = api.pobierzStan();
    http.expectOne('/api/v1/firma/stan-poczatkowy').flush({}, { status: 404, statusText: 'NF' });
    expect(await p).toBeNull();
  });

  it('pobierzStan przekazuje rok, a inne błędy propaguje', async () => {
    const p = api.pobierzStan(2026);
    http
      .expectOne((r) => r.url === '/api/v1/firma/stan-poczatkowy' && r.params.get('rok') === '2026')
      .flush({}, { status: 500, statusText: 'err' });
    await expect(p).rejects.toBeTruthy();
  });

  it('zapis, zatwierdzenie i korekta używają właściwych tras; kwoty zostają tekstem', async () => {
    const z = api.zapiszStan(2026, WARTOSCI);
    const reqZ = http.expectOne('/api/v1/firma/stan-poczatkowy');
    expect(reqZ.request.method).toBe('PUT');
    expect(reqZ.request.body.wartosci.przychodNarastajaco).toBe('100.50');
    reqZ.flush({});
    await z;

    const t = api.zatwierdzStan(2026);
    const reqT = http.expectOne(
      (r) => r.url === '/api/v1/firma/stan-poczatkowy/zatwierdz' && r.params.get('rok') === '2026',
    );
    expect(reqT.request.method).toBe('POST');
    reqT.flush({});
    await t;

    const k = api.korygujStan(2026, WARTOSCI, 'pomyłka');
    const reqK = http.expectOne('/api/v1/firma/stan-poczatkowy/korekta');
    expect(reqK.request.body).toMatchObject({ rok: 2026, powod: 'pomyłka' });
    reqK.flush({});
    await k;
  });

  it('normalizujKwote akceptuje przecinek i odrzuca śmieci', () => {
    expect(normalizujKwote(' 12,5 ')).toBe('12.5');
    expect(normalizujKwote('-3.07')).toBe('-3.07');
    expect(normalizujKwote('1.234')).toBeNull();
    expect(normalizujKwote('abc')).toBeNull();
    expect(normalizujKwote('')).toBeNull();
  });
});
