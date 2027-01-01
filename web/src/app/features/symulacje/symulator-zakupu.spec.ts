import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SymulatorZakupu } from './symulator-zakupu';

const URL = '/api/v1/symulacje/zakup';

const pole = (name: string, type: string) => ({
  name,
  type,
  label: name,
  order: 1,
  section: null,
  required: false,
  minLength: null,
  maxLength: null,
  min: null,
  max: null,
  pattern: null,
  options: null,
  lookupSource: null,
  visible: true,
  editable: true,
  visibleWhen: null,
  requiredWhen: null,
});

const wariant = (finansowanie: string, metodaNazwa: string | null, uwagi: string[] = []) => ({
  finansowanie,
  finansowanieNazwa: finansowanie,
  metoda: metodaNazwa,
  metodaNazwa,
  zaplata: '24600.00',
  vatOdliczony: '4600.00',
  koszt: '20000.00',
  mniejPodatku: '3614.00',
  mniejZdrowotnej: '980.00',
  kosztPoPodatkach: '15406.00',
  lata: [
    {
      rok: 2026,
      zaplata: '24600.00',
      vatOdliczony: '4600.00',
      koszt: '20000.00',
      mniejPodatku: '3614.00',
      mniejZdrowotnej: '980.00',
    },
  ],
  uwagi,
});

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

async function start() {
  TestBed.configureTestingModule({
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
  });
  const fixture = TestBed.createComponent(SymulatorZakupu);
  fixture.detectChanges();
  const http = TestBed.inject(HttpTestingController);
  http.expectOne(URL + '/metadane-formularza').flush({
    pola: [pole('data', 'date'), pole('cenaNetto', 'money'), pole('odliczamVat', 'boolean')],
    uklad: null,
    dzis: '2026-12-21',
    odliczamVat: true,
  });
  await ustal(fixture);
  const el = fixture.nativeElement as HTMLElement;
  const wyslij = async () => {
    el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    return http.expectOne((r) => r.method === 'POST' && r.url === URL);
  };
  return { fixture, el, wyslij };
}

describe('SymulatorZakupu', () => {
  it('wysyła podpowiedzi firmy i pokazuje warianty, uwagi i pominięte', async () => {
    const s = await start();
    const z = await s.wyslij();
    expect(z.request.body).toMatchObject({ data: '2026-12-21', odliczamVat: true });
    z.flush({
      lata: 5,
      formaNazwa: 'Podatek liniowy',
      przychod: '300000.00',
      koszty: '60000.00',
      cenaBrutto: '24600.00',
      stawkaAmortyzacji: '30',
      warianty: [
        wariant('Gotówka', 'Jednorazowo', ['Warunek: nowy']),
        wariant('Leasing operacyjny', null),
      ],
      pominiete: [{ finansowanie: 'Gotówka', metoda: 'Do 10 000 zł', powod: 'Za drogie.' }],
      ostrzezenia: ['Kilka stawek.'],
      zalozenia: ['Bez paliwa.'],
      zastrzezenie: 'To szacunek.',
    });
    await ustal(s.fixture);
    const wiersze = s.el.querySelector('table')!.querySelectorAll('tbody tr');
    expect(wiersze.length).toBe(2);
    expect(wiersze[0]!.textContent).toContain('Gotówka, Jednorazowo');
    expect(wiersze[0]!.textContent).toContain('najtaniej');
    expect(wiersze[1]!.textContent).not.toContain('najtaniej');
    const teksty = [
      'Warunek: nowy',
      'Gotówka, Do 10 000 zł: Za drogie.',
      'Kilka stawek.',
      'Bez paliwa.',
      'To szacunek.',
    ];
    for (const t of teksty) {
      expect(s.el.textContent).toContain(t);
    }
  });

  it('pokazuje błąd serwera i chowa poprzedni wynik', async () => {
    const s = await start();
    const z = await s.wyslij();
    z.flush(
      { title: 'Niepoprawne', status: 400, errors: { cenaNetto: ['Podaj cenę.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Podaj cenę.');
    expect(s.el.querySelector('table')).toBeNull();
  });
});
