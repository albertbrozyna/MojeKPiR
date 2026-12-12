import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AkcjeService, DaneDostosowania } from './akcje.service';

const DANE: DaneDostosowania = {
  ukryta: false,
  etykieta: 'Do archiwum',
  kolejnosc: -5,
  grupa: null,
  ikona: 'inventory_2',
  potwierdzenie: null,
  skrot: null,
  styl: 'danger',
};

describe('AkcjeService', () => {
  let api: AkcjeService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AkcjeService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pobiera katalog i dostosowania typu zasobu', async () => {
    const k = api.katalog();
    http.expectOne('/api/v1/akcje/katalog').flush([]);
    expect(await k).toEqual([]);

    const d = api.dostosowania('kontrahent');
    const req = http.expectOne((r) => r.url === '/api/v1/akcje/dostosowania');
    expect(req.request.params.get('typZasobu')).toBe('kontrahent');
    req.flush([]);
    await d;
  });

  it('tworzy dostosowanie z zakresem, typem i kodem akcji', async () => {
    const p = api.utworz('ja', 'kontrahent', 'archiwizuj', DANE);
    const req = http.expectOne('/api/v1/akcje/dostosowania');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      zakres: 'ja',
      typZasobu: 'kontrahent',
      kodAkcji: 'archiwizuj',
      dane: DANE,
    });
    req.flush({});
    await p;
  });

  it('zmienia i usuwa po identyfikatorze', async () => {
    const z = api.zmien('x1', DANE);
    const put = http.expectOne('/api/v1/akcje/dostosowania/x1');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual(DANE);
    put.flush({});
    await z;

    const u = api.usun('x1');
    const del = http.expectOne('/api/v1/akcje/dostosowania/x1');
    expect(del.request.method).toBe('DELETE');
    del.flush(null);
    await u;
  });
});
