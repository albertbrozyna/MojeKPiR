import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ZdrowieKsiegi, ZdrowieKsiegiEkran } from './zdrowie-ksiegi';

const URL = '/api/v1/zdrowie-ksiegi';

const WYNIK: ZdrowieKsiegi = {
  okres: '2026-11',
  od: '2026-11-01',
  do: '2026-11-30',
  stan: 'Bledy',
  pelne: false,
  bledy: 2,
  ostrzezenia: 0,
  kontrole: [
    {
      kod: 'vat',
      tytul: 'Dokumenty bez zapisu VAT',
      opis: 'Opis VAT',
      stan: 'Bledy',
      uwaga: null,
      bledy: 2,
      ostrzezenia: 0,
      ustalenia: [
        { poziom: 'Blad', tekst: 'Brak FV/1', data: '2026-11-10', link: '/faktury/1%2F2?x=1' },
      ],
    },
    {
      kod: 'ksef',
      tytul: 'Różnice z KSeF',
      opis: 'Opis KSeF',
      stan: 'Niesprawdzona',
      uwaga: 'Brak połączenia',
      bledy: 0,
      ostrzezenia: 0,
      ustalenia: [],
    },
  ],
};

async function otworz(adres: string) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([{ path: 'zdrowie-ksiegi', component: ZdrowieKsiegiEkran }]),
    ],
  });
  const harness = await RouterTestingHarness.create();
  await harness.navigateByUrl(adres, ZdrowieKsiegiEkran);
  const el = harness.routeNativeElement as HTMLElement;
  return { harness, el, http: TestBed.inject(HttpTestingController) };
}

describe('ZdrowieKsiegiEkran', () => {
  it('bierze okres z adresu, pokazuje sprawy, uwagi i link do dokumentu', async () => {
    const { harness, el, http } = await otworz('/zdrowie-ksiegi?okres=2026-11');
    http.expectOne(`${URL}?okres=2026-11`).flush(WYNIK);
    harness.detectChanges();

    expect(el.querySelector('.stan')?.textContent).toContain('błędy 2, ostrzeżenia 0');
    expect(el.querySelector('.stan')?.textContent).toContain('nie wykonano');
    expect(el.querySelector('li a')?.getAttribute('href')).toBe('/faktury/1%2F2?x=1');
    expect(el.textContent).toContain('Pokazano 1 z 2');
    expect(el.textContent).toContain('Brak połączenia');
    expect(el.querySelector('#kontrola-ksef')?.textContent).toContain('nie sprawdzono');
  });

  it('bez okresu w adresie zostawia wybór serwerowi, a zmiana okresu trafia do adresu', async () => {
    const { harness, el, http } = await otworz('/zdrowie-ksiegi');
    http.expectOne(URL).flush({ ...WYNIK, stan: 'Ok', pelne: true, bledy: 0, kontrole: [] });
    harness.detectChanges();
    expect(el.textContent).toContain('wszystko się zgadza');

    const pole = el.querySelector('input')!;
    expect(pole.value).toBe('2026-11');
    pole.value = '2026-Q4';
    pole.dispatchEvent(new Event('input'));
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await new Promise((res) => setTimeout(res));
    await harness.fixture.whenStable();
    http.expectOne(`${URL}?okres=2026-Q4`).flush({ ...WYNIK, okres: '2026-Q4' });
    harness.detectChanges();
    expect(el.querySelector('.stan')?.textContent).toContain('2026-Q4');
  });

  it('pokazuje błąd okresu i pozwala sprawdzić ponownie', async () => {
    const { harness, el, http } = await otworz('/zdrowie-ksiegi?okres=zle');
    http
      .expectOne(`${URL}?okres=zle`)
      .flush(
        { title: 'Błąd', errors: { okres: ['Okres w postaci RRRR-MM.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    harness.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Okres w postaci');
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    http.expectOne(`${URL}?okres=zle`).flush(WYNIK);
    harness.detectChanges();
    expect(el.querySelector('[role=alert]')).toBeNull();
  });
});
