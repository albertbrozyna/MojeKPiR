import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SessionService } from './session.service';

describe('SessionService', () => {
  let sesja: SessionService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    sesja = TestBed.inject(SessionService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('401 na kontekście oznacza brak sesji, nie błąd', async () => {
    const p = sesja.zaladuj();
    http.expectOne('/api/v1/me/kontekst').flush({}, { status: 401, statusText: 'Unauthorized' });
    await p;
    expect(sesja.zalogowany()).toBe(false);
    expect(sesja.gotowy()).toBe(true);
  });

  it('logowanie z MFA nie ładuje kontekstu i zwraca mfaToken', async () => {
    const p = sesja.zaloguj('a@b.pl', 'x');
    http.expectOne('/bff/login').flush({ authenticated: false, mfaRequired: true, mfaToken: 't' });
    expect(await p).toEqual({ authenticated: false, mfaRequired: true, mfaToken: 't' });
    expect(sesja.zalogowany()).toBe(false);
  });

  it('po zalogowaniu odświeża CSRF i ładuje kontekst', async () => {
    const p = sesja.zaloguj('a@b.pl', 'x');
    http.expectOne('/bff/login').flush({ authenticated: true, tenantId: null });
    await Promise.resolve();
    http.expectOne('/bff/csrf').flush({ headerName: 'X-CSRF', token: 'abc' });
    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/me/kontekst').flush({ email: 'a@b.pl', navigation: [], firms: [] });
    await p;
    expect(sesja.zalogowany()).toBe(true);
  });
});
