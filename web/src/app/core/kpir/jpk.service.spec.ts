import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { JpkService, nazwaZNaglowka } from './jpk.service';

describe('JpkService', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return { api: TestBed.inject(JpkService), http: TestBed.inject(HttpTestingController) };
  }

  it('nazwa pliku z Content-Disposition', () => {
    expect(nazwaZNaglowka(`attachment; filename="a.xml"; filename*=UTF-8''b%20c.xml`, 'x')).toBe(
      'b c.xml',
    );
    expect(nazwaZNaglowka('attachment; filename="a.xml"', 'x')).toBe('a.xml');
    expect(nazwaZNaglowka(null, 'x')).toBe('x');
  });

  it('generowanie wysyła Idempotency-Key, lista filtruje po roku, pobranie zwraca blob z nazwą', async () => {
    const { api, http } = utworz();
    const g = api.generuj({
      celZlozenia: 1,
      rok: 2026,
      dataOd: null,
      dataDo: null,
      podatnik: null,
      wynagrodzeniaWNaturze: null,
    });
    const r = http.expectOne('/api/v1/kpir/jpk/pkpir');
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ plik: { id: 'p1' }, ostrzezenia: ['w'] });
    expect((await g).ostrzezenia).toEqual(['w']);

    const l = api.lista(2026);
    http.expectOne((x) => x.url === '/api/v1/kpir/jpk' && x.params.get('rok') === '2026').flush([]);
    await l;

    const p = api.pobierzTresc('p1');
    http.expectOne('/api/v1/kpir/jpk/p1/plik').flush(new Blob(['<x/>']), {
      headers: { 'Content-Disposition': 'attachment; filename="JPK.xml"' },
    });
    const plik = await p;
    expect(plik.nazwa).toBe('JPK.xml');
    expect(plik.blob.size).toBe(4);

    const w = api.oznaczWyslany('p1', '2027-02-01', null);
    const o = http.expectOne('/api/v1/kpir/jpk/p1/oznacz-wyslany');
    expect(o.request.body).toEqual({ dataWyslania: '2027-02-01', numerReferencyjny: null });
    o.flush({});
    await w;
    http.verify();
  });
});
