import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { PoleSlownik } from '../../../shared/ui/pola/pole-slownik';
import { SlownikFormularz, przesun } from './slownik-formularz';
import { doSlownika, doWierszy } from './tlumaczenia-edytor';

const POLE = {
  name: 'nazwa',
  type: 'text',
  label: 'Nazwa',
  order: 20,
  section: null,
  required: true,
  minLength: null,
  maxLength: 200,
  min: null,
  max: null,
  pattern: null,
  options: null,
  lookupSource: null,
  visible: true,
  editable: true,
  visibleWhen: null,
  requiredWhen: null,
};

const ID = '33333333-3333-3333-3333-333333333333';

/** Pozwala dokończyć łańcuch `await` w komponencie po odpowiedzi HTTP. */
const chwila = () => new Promise((r) => setTimeout(r, 0));

function slownik(wbudowany = false) {
  return {
    id: wbudowany ? null : ID,
    kod: 'branze',
    nazwa: 'Branże',
    nazwaTlumaczenia: { en: 'Industries' },
    nazwaWyswietlana: 'Branże',
    opis: null,
    aktywny: true,
    wbudowany,
    liczbaPozycji: 2,
    pozycje: [
      {
        kod: 'it',
        etykieta: 'Informatyka',
        etykietaTlumaczenia: {},
        etykietaWyswietlana: 'Informatyka',
        kolejnosc: 10,
        aktywna: true,
        kolor: '#00aaff',
        wartosc: null,
      },
      {
        kod: 'handel',
        etykieta: 'Handel',
        etykietaTlumaczenia: {},
        etykietaWyswietlana: 'Handel',
        kolejnosc: 20,
        aktywna: false,
        kolor: null,
        wartosc: '47',
      },
    ],
  };
}

describe('Słowniki — funkcje pomocnicze', () => {
  it('przesun zamienia sąsiednie pozycje i ignoruje wyjście poza listę', () => {
    expect(przesun(['a', 'b', 'c'], 1, -1)).toEqual(['b', 'a', 'c']);
    expect(przesun(['a', 'b', 'c'], 1, 1)).toEqual(['a', 'c', 'b']);
    expect(przesun(['a', 'b'], 0, -1)).toEqual(['a', 'b']);
  });

  it('tłumaczenia: puste wiersze pomijane, przycinanie', () => {
    expect(
      doSlownika([
        { jezyk: ' en ', tekst: ' IT ' },
        { jezyk: '', tekst: 'x' },
        { jezyk: 'de', tekst: ' ' },
      ]),
    ).toEqual({ en: 'IT' });
    expect(doWierszy({ en: 'IT' })).toEqual([{ jezyk: 'en', tekst: 'IT' }]);
    expect(doWierszy(null)).toEqual([]);
  });
});

describe('SlownikFormularz', () => {
  function utworz(kod: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => kod } } } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SlownikFormularz);
    fixture.detectChanges();
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('nowy słownik: pobiera tylko metadane formularza', async () => {
    const { fixture, http, el } = utworz('nowy');
    http.expectOne((r) => r.url === '/api/v1/slowniki/metadane-formularza').flush({ pola: [POLE] });
    await chwila();
    fixture.detectChanges();
    http.verify();
    expect(el.querySelector('h1')?.textContent).toContain('Nowy słownik');
    expect(el.textContent).toContain('Tłumaczenia nazwy');
  });

  it('istniejący słownik: szuka po kodzie, ładuje szczegóły z akcjami i pokazuje pozycje', async () => {
    const { fixture, http, el } = utworz('branze');
    http
      .expectOne((r) => r.url === '/api/v1/slowniki' && r.params.get('q') === 'branze')
      .flush({ items: [slownik()], nextCursor: null });
    await chwila();
    http.expectOne(`/api/v1/slowniki/${ID}`).flush({
      data: slownik(),
      _actions: [
        { id: 'edytuj', label: 'Edytuj', method: 'PUT', href: '', enabled: true },
        { id: 'dezaktywuj', label: 'Dezaktywuj', method: 'POST', href: '', enabled: true },
      ],
    });
    await chwila();
    http
      .expectOne(
        (r) => r.url === '/api/v1/slowniki/metadane-formularza' && r.params.get('id') === ID,
      )
      .flush({ pola: [POLE] });
    await chwila();
    fixture.detectChanges();
    http.verify();
    expect(el.querySelector('h1')?.textContent).toContain('Branże');
    expect(el.textContent).toContain('Informatyka');
    expect(el.textContent).toContain('nieaktywna');
    expect(el.textContent).toContain('Nowa pozycja');
  });

  it('słownik wbudowany: tylko do odczytu, bez metadanych formularza', async () => {
    const { fixture, http, el } = utworz('branze');
    http
      .expectOne((r) => r.url === '/api/v1/slowniki')
      .flush({ items: [slownik(true)], nextCursor: null });
    await chwila();
    fixture.detectChanges();
    http.verify();
    expect(el.textContent).toContain('tylko do odczytu');
    expect(el.textContent).not.toContain('Nowa pozycja');
  });
});

describe('PoleSlownik', () => {
  it('pobiera pozycje słownika i pokazuje nieaktywną tylko, gdy jest bieżącą wartością', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(PoleSlownik);
    fixture.componentRef.setInput('etykieta', 'Segment');
    fixture.componentRef.setInput('zrodlo', 'segmenty');
    fixture.componentInstance.writeValue('stara');
    fixture.detectChanges();
    http
      .expectOne(
        (r) =>
          r.url === '/api/v1/slowniki/segmenty/pozycje' && r.params.get('wszystkie') === 'true',
      )
      .flush([
        { kod: 'mala', etykieta: 'Mała', kolejnosc: 10, aktywna: true, kolor: null, wartosc: null },
        {
          kod: 'stara',
          etykieta: 'Stara',
          kolejnosc: 20,
          aktywna: false,
          kolor: null,
          wartosc: null,
        },
        {
          kod: 'inna',
          etykieta: 'Inna',
          kolejnosc: 30,
          aktywna: false,
          kolor: null,
          wartosc: null,
        },
      ]);
    await chwila();
    fixture.detectChanges();
    http.verify();
    const opcje = (fixture.componentInstance as unknown as { opcje: () => { kod: string }[] })
      .opcje()
      .map((o) => o.kod);
    expect(opcje).toEqual(['mala', 'stara', 'inna']);
    expect(fixture.nativeElement.textContent).toContain('Segment');
  });
});
