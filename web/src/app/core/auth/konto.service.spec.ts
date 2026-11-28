import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { KontoService } from './konto.service';

describe('KontoService', () => {
  let konto: KontoService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    konto = TestBed.inject(KontoService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('rejestracja wysyła e-mail i hasło do API', async () => {
    const p = konto.zarejestruj('a@b.pl', 'haslo-haslo-1');
    const req = http.expectOne('/api/v1/auth/register');
    expect(req.request.body).toEqual({ email: 'a@b.pl', password: 'haslo-haslo-1' });
    req.flush({});
    await p;
  });

  it('reset hasła przekazuje token i nowe hasło', async () => {
    const p = konto.resetujHaslo('a@b.pl', 'tok', 'nowe-haslo-123');
    const req = http.expectOne('/api/v1/auth/reset-password');
    expect(req.request.body).toEqual({
      email: 'a@b.pl',
      token: 'tok',
      newPassword: 'nowe-haslo-123',
    });
    req.flush({});
    await p;
  });

  it('tworzenie firmy wysyła nazwę', async () => {
    const p = konto.utworzFirme('ACME');
    const req = http.expectOne('/api/v1/firmy');
    expect(req.request.body).toEqual({ nazwa: 'ACME' });
    req.flush({ id: 'x', nazwa: 'ACME' });
    expect((await p).nazwa).toBe('ACME');
  });

  it('zmiana hasła i odwołanie sesji trafiają do właściwych endpointów', async () => {
    const a = konto.zmienHaslo('stare', 'nowe-haslo-123');
    const r1 = http.expectOne('/api/v1/account/change-password');
    expect(r1.request.body).toEqual({ currentPassword: 'stare', newPassword: 'nowe-haslo-123' });
    r1.flush({});
    await a;
    const b = konto.odwolajSesje('abc');
    const r2 = http.expectOne('/api/v1/account/sessions/abc');
    expect(r2.request.method).toBe('DELETE');
    r2.flush({});
    await b;
  });
});
