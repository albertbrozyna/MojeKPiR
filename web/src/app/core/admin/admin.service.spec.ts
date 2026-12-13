import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AdminService } from './admin.service';

describe('AdminService', () => {
  let api: AdminService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AdminService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('katalog uprawnień spłaszcza grupy moduł/zasób do listy', async () => {
    const u = (kod: string) => ({ kod, akcja: 'a', opis: 'o', tylkoWlasciciel: false });
    const p = api.katalogUprawnien();
    http.expectOne('/api/v1/uprawnienia').flush([
      {
        modul: 'kontrahenci',
        zasob: 'kontrahenci',
        uprawnienia: [u('kontrahenci.odczyt'), u('kontrahenci.edycja')],
      },
      { modul: 'firma', zasob: 'firma', uprawnienia: [u('firma.odczyt')] },
    ]);
    expect((await p).map((x) => x.kod)).toEqual([
      'kontrahenci.odczyt',
      'kontrahenci.edycja',
      'firma.odczyt',
    ]);
  });

  it('zaproszenie niesie Idempotency-Key', async () => {
    const p = api.zapros('a@b.pl', 'r1');
    const req = http.expectOne('/api/v1/zaproszenia');
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(req.request.body).toEqual({ email: 'a@b.pl', rolaId: 'r1' });
    req.flush({});
    await p;
  });

  it('audyt przekazuje filtry i kursor jako parametry', async () => {
    const p = api.audyt({ akcja: 'x', kursor: 5 });
    const req = http.expectOne((r) => r.url === '/api/v1/audyt');
    expect(req.request.params.get('akcja')).toBe('x');
    expect(req.request.params.get('kursor')).toBe('5');
    expect(req.request.params.get('limit')).toBe('50');
    req.flush({ items: [], nextCursor: null });
    await p;
  });

  it('klucz API: sekret zwracany z odpowiedzi tworzenia', async () => {
    const p = api.utworzKlucz('k', ['a.b'], 30);
    http.expectOne('/api/v1/klucze-api').flush({ klucz: { id: '1' }, sekret: 'tajny' });
    expect((await p).sekret).toBe('tajny');
  });
});
