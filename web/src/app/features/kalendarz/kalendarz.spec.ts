import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Kalendarz } from './kalendarz';

const ZRODLA = [
  {
    kod: 'zus',
    nazwa: 'Terminy ZUS',
    status: 'Zweryfikowane',
    wlaczone: true,
    wlaczoneDomyslnie: true,
    uwagi: null,
  },
  {
    kod: 'przyklad-niezweryfikowany',
    nazwa: 'Przykład (niezweryfikowany)',
    status: 'Niezweryfikowane',
    wlaczone: false,
    wlaczoneDomyslnie: false,
    uwagi: null,
  },
];
const WPIS_WLASNY = {
  id: 'wlasny:t1:20260310',
  data: '2026-03-10',
  tytul: 'Wysłać paczkę',
  opis: null,
  zrodlo: 'wlasny',
  zrodloNazwa: 'Własne',
  status: 'Wlasny',
  terminId: 't1',
  klucz: null,
  podstawa: null,
  wykonany: false,
  kwota: null,
  link: null,
};
const WPIS_PRZYKLAD = {
  id: 'przyklad-niezweryfikowany:przyklad:2026-03',
  data: '2026-03-20',
  tytul: '[PRZYKŁAD, niezweryfikowane] Termin przykładowy',
  opis: null,
  zrodlo: 'przyklad-niezweryfikowany',
  zrodloNazwa: 'Przykład (niezweryfikowany)',
  status: 'Niezweryfikowane',
  terminId: null,
  klucz: 'przyklad:2026-03',
  podstawa: null,
  wykonany: false,
  kwota: null,
  link: null,
};
const WPIS_ZUS = {
  ...WPIS_PRZYKLAD,
  id: 'zus:2026-02',
  tytul: 'Składki ZUS za 2026-02',
  zrodlo: 'zus',
  zrodloNazwa: 'Terminy ZUS',
  status: 'Zweryfikowane',
  kwota: '1646.47',
  link: '/zus/skladki/2026-02',
};

describe('Kalendarz (widok listy)', () => {
  async function start(wpisy: unknown[]) {
    TestBed.configureTestingModule({
      imports: [Kalendarz],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Kalendarz);
    fixture.detectChanges();
    http.expectOne('/api/v1/kalendarz/zrodla').flush(ZRODLA);
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/v1/kalendarz').flush(wpisy);
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje wpisy i oznacza źródła niezweryfikowane', async () => {
    const { el, http } = await start([WPIS_WLASNY, WPIS_PRZYKLAD]);
    const wiersze = el.querySelectorAll('[data-testid="wpis"]');
    expect(wiersze.length).toBe(2);
    expect(wiersze[0]?.textContent).toContain('Wysłać paczkę');
    expect(wiersze[0]?.textContent).not.toContain('niezweryfikowane');
    expect(wiersze[1]?.textContent).toContain('niezweryfikowane');
    expect(el.querySelectorAll('[data-testid="zrodlo"]').length).toBe(2);
    http.verify();
  });

  it('pokazuje komunikat dla pustego przedziału', async () => {
    const { el } = await start([]);
    expect(el.textContent).toContain('Brak terminów w wybranym przedziale.');
  });

  it('termin firmy ma kwotę i odnośnik, a oznaczenie wykonania odświeża widok', async () => {
    const { el, http, fixture } = await start([WPIS_ZUS]);
    const wiersz = el.querySelector('[data-testid="wpis"]')!;
    expect(wiersz.textContent).toContain('1\u00a0646,47');
    expect(wiersz.querySelector('a')?.getAttribute('href')).toBe('/zus/skladki/2026-02');
    (wiersz.querySelector('input[type="checkbox"]') as HTMLInputElement).click();
    const put = http.expectOne('/api/v1/kalendarz/wykonane');
    expect(put.request.body).toEqual({ id: 'zus:2026-02', wykonany: true });
    put.flush(null);
    await fixture.whenStable();
    http
      .expectOne((r) => r.url === '/api/v1/kalendarz')
      .flush([{ ...WPIS_ZUS, wykonany: true, kwota: '0.00' }]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="wpis"]')?.classList).toContain('wykonany');
    http.verify();
  });

  it('włączenie źródła wysyła PUT i odświeża widok', async () => {
    const { el, http, fixture } = await start([]);
    const checkbox = el.querySelectorAll('[data-testid="zrodlo"] input[type="checkbox"]')[1];
    (checkbox as HTMLInputElement).click();
    await fixture.whenStable();

    const put = http.expectOne('/api/v1/kalendarz/zrodla');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ kod: 'przyklad-niezweryfikowany', wlaczone: true });
    put.flush({ ...ZRODLA[1], wlaczone: true });
    await fixture.whenStable();
    http.expectOne('/api/v1/kalendarz/zrodla').flush(ZRODLA);
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/v1/kalendarz').flush([WPIS_PRZYKLAD]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="wpis"]').length).toBe(1);
    http.verify();
  });

  it('pokazuje komunikat o braku uprawnień przy 403', async () => {
    TestBed.configureTestingModule({
      imports: [Kalendarz],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Kalendarz);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/kalendarz/zrodla')
      .flush({ status: 403 }, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable();
    await Promise.resolve();
    fixture.detectChanges();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]')?.textContent,
    ).toContain('Brak uprawnień');
  });
});
