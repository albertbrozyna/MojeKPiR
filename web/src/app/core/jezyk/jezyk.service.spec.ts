import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { jezykInterceptor } from './jezyk.interceptor';
import { JezykService } from './jezyk.service';

const JEZYKI = [
  { kod: 'pl', nazwa: 'Polski', domyslny: true, kluczy: 2, doPrzetlumaczenia: 0 },
  { kod: 'en', nazwa: 'English', domyslny: false, kluczy: 2, doPrzetlumaczenia: 0 },
];

describe('JezykService', () => {
  let svc: JezykService;
  let http: HttpTestingController;

  beforeEach(() => {
    vi.spyOn(navigator, 'language', 'get').mockReturnValue('pl-PL');
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([jezykInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    svc = TestBed.inject(JezykService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('anonimowy: ładuje język domyślny i tłumaczy z parametrami; brak klucza zwraca klucz', async () => {
    const p = svc.start(false);
    http.expectOne('/api/v1/tlumaczenia/jezyki').flush(JEZYKI);
    await Promise.resolve();
    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/tlumaczenia/pl').flush({
      jezyk: 'pl',
      wersja: 'v1',
      komunikaty: { 'a.b': 'Witaj {kto}' },
    });
    await p;
    expect(svc.biezacy()).toBe('pl');
    expect(svc.t('a.b', { kto: 'Ala' })).toBe('Witaj Ala');
    expect(svc.t('brak.klucza')).toBe('brak.klucza');
  });

  it('zalogowany: bierze język z ustawień, przełączenie zapisuje preferencję i wysyła Accept-Language', async () => {
    const p = svc.start(true);
    http.expectOne('/api/v1/tlumaczenia/jezyki').flush(JEZYKI);
    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/tlumaczenia/ustawienia').flush({
      uzytkownik: null,
      firma: null,
      domyslny: 'pl',
      biezacy: 'en',
      zrodlo: 'domyslny',
    });
    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/tlumaczenia/en').flush({ jezyk: 'en', wersja: 'v1', komunikaty: {} });
    await p;
    expect(svc.biezacy()).toBe('en');

    const z = svc.ustaw('pl', true);
    const katalog = http.expectOne('/api/v1/tlumaczenia/pl');
    expect(katalog.request.headers.get('Accept-Language')).toBe('en');
    katalog.flush({ jezyk: 'pl', wersja: 'v1', komunikaty: {} });
    await new Promise((r) => setTimeout(r));
    const put = http.expectOne('/api/v1/tlumaczenia/ustawienia/uzytkownik');
    expect(put.request.body).toEqual({ jezyk: 'pl' });
    put.flush({});
    await z;
    expect(svc.biezacy()).toBe('pl');
  });

  it('nieznany język spada na domyślny', async () => {
    const p = svc.start(false);
    http.expectOne('/api/v1/tlumaczenia/jezyki').flush(JEZYKI);
    await new Promise((r) => setTimeout(r));
    http.expectOne('/api/v1/tlumaczenia/pl').flush({ jezyk: 'pl', wersja: 'v', komunikaty: {} });
    await p;
    const z = svc.ustaw('xx', false);
    http.expectOne('/api/v1/tlumaczenia/pl').flush({ jezyk: 'pl', wersja: 'v', komunikaty: {} });
    await z;
    expect(svc.biezacy()).toBe('pl');
  });
});
