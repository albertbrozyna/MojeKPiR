import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Weryfikacja, opisWyniku } from '../../core/kontrahenci/weryfikacje.service';
import { KontrahentFormularz } from './kontrahent-formularz';

const dowod: Weryfikacja = {
  id: 'w1',
  rodzaj: 'WykazRachunek',
  identyfikator: '5260250274',
  rachunek: 'PL61…2874',
  naDzien: '2026-12-24',
  wynik: 'Niepotwierdzony',
  kodStatusu: 'Czynny',
  identyfikatorZapytania: 'abc-1',
  zrodlo: 'Online',
  nieaktualna: false,
  powod: null,
  wykonanoO: '2026-12-24T10:00:00Z',
};

const pole = (name: string, type: string, extra: object = {}) => ({
  name,
  type,
  label: name,
  order: 1,
  section: 'Dane',
  required: false,
  visible: true,
  visibleWhen: null,
  requiredWhen: null,
  options: null,
  editable: true,
  ...extra,
});

const pola = [
  pole('nazwa', 'text'),
  pole('email', 'text'),
  pole('identyfikator', 'text'),
  pole('kraj', 'text'),
];

const kolumny = ['naDzien', 'rodzaj', 'wynik', 'identyfikatorZapytania'].map((name, i) => ({
  name,
  label: name,
  type: 'text',
  order: i,
}));

describe('KontrahentFormularz — wykaz VAT i VIES', () => {
  let fixture: ComponentFixture<KontrahentFormularz>;
  let http: HttpTestingController;

  const el = () => fixture.nativeElement as HTMLElement;
  const tick = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    }
  };
  const przycisk = (tekst: string) =>
    [...el().querySelectorAll('button')].find((b) => b.textContent.includes(tekst));

  function utworz(id: string | null): void {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}) } },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(KontrahentFormularz);
    fixture.detectChanges();
  }

  const metadane = () =>
    http
      .expectOne((r) => r.url === '/api/v1/kontrahenci/metadane-formularza')
      .flush({ pola, uklad: null });

  async function karta(wlaczone: boolean, status = 'DoWeryfikacji', ostrzezenia: string[] = []) {
    metadane();
    await tick();
    http.expectOne('/api/v1/kontrahenci/k1').flush({
      data: {
        kontrahent: { nazwa: 'Dostawca', kraj: 'PL' },
        rachunki: [{ id: 'r1', numer: 'PL61', waluta: 'PLN', statusWeryfikacji: status }],
        ostrzezenia,
      },
      _actions: [
        {
          id: 'sprawdz-wykaz',
          label: 'Sprawdź w wykazie VAT',
          method: 'POST',
          href: '/x',
          enabled: wlaczone,
          disabledReason: null,
        },
      ],
    });
    await tick();
  }

  it('sprawdza rachunek i pokazuje ostrzeżenie, status oraz dowód', async () => {
    utworz('k1');
    await karta(true);
    http
      .expectOne('/api/v1/kontrahenci/weryfikacje/metadane-listy')
      .flush({ columns: kolumny, filters: [], sorts: [] });
    http.match('/api/v1/kontrahenci/k1/weryfikacje').forEach((r) => r.flush([]));
    await tick();
    expect(el().textContent).toContain('niesprawdzony');
    expect(el().textContent).toContain('nie był jeszcze sprawdzany');

    el().querySelector<HTMLButtonElement>('li button')!.click();
    const zadanie = http.expectOne('/api/v1/kontrahenci/k1/rachunki/r1/weryfikuj');
    expect(zadanie.request.method).toBe('POST');
    zadanie.flush(dowod);
    await tick();
    await karta(true, 'SpozaWykazu', ['Rachunku nie było w wykazie']);
    http.match('/api/v1/kontrahenci/k1/weryfikacje').forEach((r) => r.flush([dowod]));
    await tick();
    expect(el().querySelector('.ostrzezenie')?.textContent).toContain(
      'Rachunku nie było w wykazie',
    );
    expect(el().textContent).toContain('poza wykazem VAT');
    const wiersz = el().querySelector('mkp-historia-weryfikacji tbody tr')!.textContent;
    expect(wiersz).toContain('24.12.2026');
    expect(wiersz).toContain('Niepotwierdzony');
    expect(wiersz).toContain('abc-1');
  });

  it('przy wyłączonym połączeniu nie proponuje sprawdzenia rachunku', async () => {
    utworz('k1');
    await karta(false);
    expect(el().querySelector('li button')).toBeNull();
  });

  it('podpowiada dane po NIP i nie kasuje wpisanych pól', async () => {
    utworz(null);
    metadane();
    await tick();
    const wejscia = () => [...el().querySelectorAll<HTMLInputElement>('mkp-dynamic-form input')];
    const email = wejscia()[1]!;
    email.value = 'a@example.com';
    email.dispatchEvent(new Event('input'));
    el().querySelector<HTMLInputElement>('.wykaz input')!.value = ' 5260250274 ';
    przycisk('Pobierz dane z wykazu VAT')!.click();
    http
      .expectOne(
        (r) => r.url === '/api/v1/weryfikacje/podmiot' && r.params.get('nip') === '5260250274',
      )
      .flush({
        nip: '5260250274',
        znaleziony: true,
        nazwa: 'Firma Testowa',
        status: 'Czynny',
        adres: 'ul. Testowa 1, 00-001 Warszawa',
        naDzien: '2026-12-24',
        nieaktualne: false,
      });
    await tick();
    expect(wejscia().map((i) => i.value)).toEqual([
      'Firma Testowa',
      'a@example.com',
      '5260250274',
      'PL',
    ]);
    expect(el().querySelector('.wykaz')!.textContent).toContain('ul. Testowa 1');

    przycisk('Pobierz dane z wykazu VAT')!.click();
    http
      .expectOne((r) => r.url === '/api/v1/weryfikacje/podmiot')
      .flush(
        { title: 'Połączenie z tą usługą jest wyłączone.', code: 'weryfikacja.wylaczona' },
        { status: 422, statusText: 'x' },
      );
    await tick();
    expect(el().querySelector('.wykaz .blad')!.textContent).toContain('wyłączone');
  });

  it('brak odpowiedzi usługi nie wygląda jak wynik negatywny', () => {
    expect(opisWyniku({ ...dowod, wynik: 'Nieustalony', kodStatusu: null })).toBe(
      'Brak odpowiedzi',
    );
    expect(opisWyniku({ ...dowod, wynik: 'Potwierdzony', nieaktualna: true })).toBe(
      'Potwierdzony (czynny podatnik VAT; odpowiedź z wcześniejszego dnia)',
    );
  });
});
