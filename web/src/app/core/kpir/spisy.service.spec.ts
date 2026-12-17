import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SpisyService, czyPoprawnaLiczba, liczbaJakoTekst } from './spisy.service';

describe('SpisyService', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return { api: TestBed.inject(SpisyService), http: TestBed.inject(HttpTestingController) };
  }

  it('normalizuje liczby', () => {
    expect(liczbaJakoTekst(' 1,5 ')).toBe('1.5');
    expect(liczbaJakoTekst('  ')).toBeNull();
    expect(czyPoprawnaLiczba('12.30')).toBe(true);
    expect(czyPoprawnaLiczba('1a')).toBe(false);
    expect(czyPoprawnaLiczba('')).toBe(true);
  });

  it('wywołuje trasy spisów, dochodu i zamknięcia roku', async () => {
    const { api, http } = utworz();
    const lista = api.lista(2026);
    http
      .expectOne((r) => r.url === '/api/v1/kpir/spisy' && r.params.get('rok') === '2026')
      .flush([]);
    expect(await lista).toEqual([]);

    const zatw = api.zatwierdz('abc', '2026-12-31', '2027-01-15');
    const r = http.expectOne('/api/v1/kpir/spisy/abc/zatwierdz');
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({ dataZakonczenia: '2026-12-31', dataWyceny: '2027-01-15' });
    r.flush({});
    await zatw;

    const dochod = api.dochod(2026, '10.00');
    http
      .expectOne(
        (x) =>
          x.url === '/api/v1/kpir/dochod' &&
          x.params.get('rok') === '2026' &&
          x.params.get('wynagrodzeniaWNaturze') === '10.00',
      )
      .flush({});
    await dochod;

    const zamk = api.zamknijRok(2026, true, null);
    const z = http.expectOne('/api/v1/kpir/lata/2026/zamknij');
    expect(z.request.body).toEqual({ bezSpisu: true, wynagrodzeniaWNaturze: null });
    z.flush({});
    await zamk;
    http.verify();
  });
});
