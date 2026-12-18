import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SrodkiTrwaleService } from './srodki-trwale.service';

describe('SrodkiTrwaleService', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return {
      api: TestBed.inject(SrodkiTrwaleService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  it('wywołuje trasy karty, operacji, naliczenia i planu', async () => {
    const { api, http } = utworz();

    const przyjecie = api.przyjmij({ nazwa: 'Laptop' }, 'k1');
    const p = http.expectOne('/api/v1/srodki-trwale');
    expect(p.request.method).toBe('POST');
    expect(p.request.headers.get('Idempotency-Key')).toBe('k1');
    p.flush({ id: 's1' });
    expect((await przyjecie).id).toBe('s1');

    const karta = api.zAkcjami('s1');
    http.expectOne('/api/v1/srodki-trwale/s1').flush({ data: { id: 's1' }, _actions: [] });
    expect((await karta)._actions).toEqual([]);

    const zmiana = api.zmien('s1', {});
    const z = http.expectOne('/api/v1/srodki-trwale/s1');
    expect(z.request.method).toBe('PUT');
    z.flush({ id: 's1' });
    await zmiana;

    const zw = api.zwiekszWartosc('s1', { kwota: '10.00' });
    http.expectOne('/api/v1/srodki-trwale/s1/zwieksz-wartosc').flush({ id: 's1' });
    await zw;

    const lik = api.zbyj('s1', false, {});
    http.expectOne('/api/v1/srodki-trwale/s1/likwidacja').flush({ id: 's1' });
    await lik;
    const spr = api.zbyj('s1', true, {});
    http.expectOne('/api/v1/srodki-trwale/s1/sprzedaz').flush({ id: 's1' });
    await spr;

    const nal = api.naliczOdpisy(2026, 4, 'k2');
    const n = http.expectOne('/api/v1/srodki-trwale/odpisy');
    expect(n.request.body).toEqual({ rok: 2026, miesiac: 4 });
    expect(n.request.headers.get('Idempotency-Key')).toBe('k2');
    n.flush({ rok: 2026, miesiac: 4, suma: '0.00', wpisKpirId: null, odpisy: [], pominiete: [] });
    expect((await nal).suma).toBe('0.00');

    const plan = api.planRoku(2026);
    http
      .expectOne(
        (r) => r.url === '/api/v1/srodki-trwale/plan-amortyzacji' && r.params.get('rok') === '2026',
      )
      .flush({ rok: 2026, pozycje: [], razem: [], suma: '0.00' });
    await plan;

    const meta = api.metadane('2026-01-01');
    http
      .expectOne(
        (r) =>
          r.url === '/api/v1/srodki-trwale/metadane' && r.params.get('naDzien') === '2026-01-01',
      )
      .flush({});
    await meta;
    const metody = api.metody();
    http.expectOne('/api/v1/srodki-trwale/metody').flush([]);
    expect(await metody).toEqual([]);

    const usun = api.usun('s1');
    const u = http.expectOne('/api/v1/srodki-trwale/s1');
    expect(u.request.method).toBe('DELETE');
    u.flush(null);
    await usun;
  });
});
