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

  it('start: jedyna firma bez aktywnej zostaje wybrana automatycznie (regresja: puste menu po logowaniu)', async () => {
    const firma = { id: 'f1', nazwa: 'Firma A' };
    const p = sesja.start();
    http.expectOne('/bff/csrf').flush({ headerName: 'X-CSRF', token: 'a' });
    await new Promise((r) => setTimeout(r));
    http
      .expectOne('/api/v1/me/kontekst')
      .flush({ email: 'a@b.pl', navigation: [], firms: [firma], activeFirm: null });
    await new Promise((r) => setTimeout(r));
    const sw = http.expectOne('/bff/switch-tenant');
    expect(sw.request.body).toEqual({ tenantId: 'f1' });
    sw.flush({});
    await new Promise((r) => setTimeout(r));
    http.expectOne('/bff/csrf').flush({ headerName: 'X-CSRF', token: 'b' });
    await new Promise((r) => setTimeout(r));
    http
      .expectOne('/api/v1/me/kontekst')
      .flush({ email: 'a@b.pl', navigation: [{ kod: 'k' }], firms: [firma], activeFirm: firma });
    await p;
    expect(sesja.kontekst()?.activeFirm?.id).toBe('f1');
  });

  it('przy wielu firmach nie wybiera żadnej samodzielnie', async () => {
    const p = sesja.start();
    http.expectOne('/bff/csrf').flush({ headerName: 'X-CSRF', token: 'a' });
    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/me/kontekst').flush({
      email: 'a@b.pl',
      navigation: [],
      firms: [{ id: 'f1' }, { id: 'f2' }],
      activeFirm: null,
    });
    await p;
    http.expectNone('/bff/switch-tenant');
  });
});
