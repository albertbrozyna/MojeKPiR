import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { EwidencjeService } from './ewidencje.service';

describe('EwidencjeService', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return { api: TestBed.inject(EwidencjeService), http: TestBed.inject(HttpTestingController) };
  }

  it('wywołuje trasy ewidencji sprzedaży', async () => {
    const { api, http } = utworz();
    const meta = api.metadaneEwidencji('2026-02-28');
    http
      .expectOne(
        (r) =>
          r.url === '/api/v1/kpir/ewidencje/metadane-formularza' &&
          r.params.get('naDzien') === '2026-02-28',
      )
      .flush({ pola: [] });
    expect((await meta).pola).toEqual([]);

    const wpis = api.wpiszDoKsiegi('e1');
    const req = http.expectOne('/api/v1/kpir/ewidencje/e1/wpisz-do-ksiegi');
    expect(req.request.method).toBe('POST');
    req.flush({ id: 'e1', status: 'Wpisana' });
    expect((await wpis).status).toBe('Wpisana');

    const usun = api.usunEwidencje('e1');
    const del = http.expectOne('/api/v1/kpir/ewidencje/e1');
    expect(del.request.method).toBe('DELETE');
    del.flush(null);
    await usun;
    http.verify();
  });

  it('wywołuje trasy faktur kasowych i metody kasowej', async () => {
    const { api, http } = utworz();
    const ustaw = api.ustawMetodeKasowa(2026, { kontynuacja: true });
    const req = http.expectOne('/api/v1/kpir/metoda-kasowa/2026');
    expect(req.request.method).toBe('PUT');
    req.flush({ rok: 2026, stosowana: true });
    expect((await ustaw).stosowana).toBe(true);

    const f = api.zmienFakture('f1', { numer: 'FV/1' });
    const put = http.expectOne('/api/v1/kpir/faktury-kasowe/f1');
    expect(put.request.body).toEqual({ numer: 'FV/1' });
    put.flush({ id: 'f1' });
    expect((await f).id).toBe('f1');
  });
});
