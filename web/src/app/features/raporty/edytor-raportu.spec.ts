import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import {
  DaneRaportu,
  RaportWlasny,
  ZrodlaRaportow,
} from '../../core/raporty/raporty-wlasne.service';
import { doDanych, dodajKolumne, przesun, pustyStan, zDanych, zPliku } from './edytor-model';
import { EdytorRaportu } from './edytor-raportu';

const pole = (klucz: string, typ: 'text' | 'money' | 'date', reszta: object = {}) => ({
  klucz,
  etykieta: klucz,
  typ,
  poleWaluty: null,
  wrazliwe: false,
  opcje: null,
  funkcje: typ === 'money' ? ['suma', 'liczba'] : ['liczba'],
  ...reszta,
});

const ZRODLA: ZrodlaRaportow = {
  zrodla: [
    {
      kod: 'faktury',
      nazwa: 'Faktury sprzedaży',
      opis: 'Wystawione faktury',
      maOkres: true,
      pola: [
        pole('kontrahent', 'text'),
        pole('waluta', 'text'),
        pole('netto', 'money', { poleWaluty: 'waluta' }),
        pole('dataWystawienia', 'date'),
      ],
    },
  ],
  operatory: {
    text: [
      { kod: 'rowne', nazwa: 'równe', minWartosci: 1, maksWartosci: 1, moznaPytac: true },
      { kod: 'puste', nazwa: 'puste', minWartosci: 0, maksWartosci: 0, moznaPytac: false },
    ],
  },
  funkcje: [
    { kod: 'suma', nazwa: 'Suma' },
    { kod: 'liczba', nazwa: 'Liczba' },
  ],
  przedzialy: [{ kod: 'miesiac', nazwa: 'Miesiąc' }],
  okresy: [{ kod: 'biezacy_rok', nazwa: 'Bieżący rok' }],
  moznaFirmowe: true,
};

const DANE: DaneRaportu = {
  nazwa: { pl: 'Sprzedaż', en: 'Sales', de: 'Verkauf' },
  opis: {},
  definicja: {
    zrodlo: 'faktury',
    kolumny: [
      { pole: 'kontrahent' },
      { pole: 'waluta' },
      { pole: 'netto', funkcja: 'suma', etykieta: { pl: 'Ile', de: 'Summe' } },
    ],
    filtry: [{ pole: 'kontrahent', operator: 'rowne', wartosci: ['Alfa'], pytaj: true }],
    sortowanie: [{ kolumna: 2, malejaco: true }],
    okres: 'biezacy_rok',
    podsumowanie: true,
    wykres: true,
  },
};
const RAPORT: RaportWlasny = {
  ...DANE,
  id: 'a1',
  kod: 'wlasny.a1',
  zakres: 'ja',
  wersja: 3,
  moznaZmieniac: true,
};

describe('model edytora raportu', () => {
  it('definicja wraca z edytora bez zmian, razem z językami, których edytor nie pokazuje', () => {
    expect(doDanych(zDanych(DANE))).toEqual(DANE);
  });

  it('sortowanie trzyma się kolumny po zmianie kolejności i znika z usuniętą kolumną', () => {
    const s = zDanych(DANE);
    const przesuniete = { ...s, kolumny: przesun(s.kolumny, 2, -1) };
    expect(doDanych(przesuniete).definicja.sortowanie).toEqual([{ kolumna: 1, malejaco: true }]);
    expect(doDanych({ ...s, kolumny: s.kolumny.slice(0, 2) }).definicja.sortowanie).toEqual([]);
  });

  it('kwota w walucie dokumentu dodaje kolumnę waluty tylko raz', () => {
    const zrodlo = ZRODLA.zrodla[0]!;
    const raz = dodajKolumne(pustyStan(), zrodlo, 'netto');
    expect(raz.kolumny.map((k) => k.pole)).toEqual(['netto', 'waluta']);
    expect(dodajKolumne(raz, zrodlo, 'netto').kolumny).toHaveLength(3);
  });

  it('plik: poprawny raport wczytuje, śmieci odrzuca', () => {
    expect(doDanych(zDanych(zPliku(JSON.stringify(DANE))!))).toEqual(DANE);
    for (const zly of ['', '[]', '{"definicja":1}', '{"definicja":{"zrodlo":1,"kolumny":[]}}']) {
      expect(zPliku(zly)).toBeNull();
    }
    expect(
      zPliku('{"definicja":{"zrodlo":"x","kolumny":[1,{"pole":5}]}}')?.definicja.kolumny,
    ).toHaveLength(1);
  });
});

describe('EdytorRaportu', () => {
  async function start(id: string | null) {
    TestBed.configureTestingModule({
      imports: [EdytorRaportu],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: '**', children: [] }]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}) } },
        },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(EdytorRaportu);
    const odswiez = async () => {
      await new Promise((r) => setTimeout(r));
      await fixture.whenStable();
      fixture.detectChanges();
    };
    fixture.detectChanges();
    http.expectOne('/api/v1/raporty/zrodla').flush(ZRODLA);
    if (id) {
      http.expectOne(`/api/v1/raporty/definicje/${id}`).flush(RAPORT);
    }
    await odswiez();
    const el = fixture.nativeElement as HTMLElement;
    const przycisk = (nazwa: string) =>
      Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === nazwa);
    return { http, el, odswiez, przycisk };
  }

  it('nowy raport: bez nazwy i kolumn nie da się zapisać', async () => {
    const { el, przycisk } = await start(null);
    expect(el.textContent).toContain('Nowy raport');
    expect(el.textContent).toContain('Dla kogo');
    expect(przycisk('Zapisz raport')?.disabled).toBe(true);
    expect(przycisk('Podgląd')?.disabled).toBe(true);
  });

  it('istniejący raport: zapis z oczekiwaną wersją i błędy walidacji z serwera', async () => {
    const { http, el, odswiez, przycisk } = await start('a1');
    expect((el.querySelector('input') as HTMLInputElement).value).toBe('Sprzedaż');
    przycisk('Zapisz raport')?.click();
    const zapis = http.expectOne('/api/v1/raporty/definicje/a1');
    expect(zapis.request.method).toBe('PUT');
    expect(zapis.request.body).toEqual({ ...DANE, oczekiwanaWersja: 3 });
    zapis.flush(
      { title: 'Błąd', errors: { 'kolumny[0]': ['Brak pola.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await odswiez();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Brak pola.');
    http.verify();
  });

  it('podgląd wysyła definicję i pokazuje wynik', async () => {
    const { http, el, odswiez, przycisk } = await start('a1');
    przycisk('Podgląd')?.click();
    const req = http.expectOne('/api/v1/raporty/definicje/podglad');
    expect(req.request.body).toEqual({ definicja: DANE.definicja });
    req.flush({
      parametry: [],
      wynik: {
        kod: 'podglad',
        nazwa: '',
        kolumny: [{ klucz: 'kontrahent', etykieta: 'Kontrahent', typ: 'text' }],
        wiersze: [['Alfa']],
        obcieto: false,
        podsumowanie: null,
      },
    });
    await odswiez();
    expect(el.querySelector('mkp-wynik-raportu')?.textContent).toContain('Alfa');
  });

  it('historia pozwala przywrócić starszą wersję', async () => {
    const { http, odswiez, przycisk } = await start('a1');
    przycisk('Historia')?.click();
    const wersja = (numer: number) => ({
      numer,
      nazwa: { pl: `W${numer}` },
      definicja: DANE.definicja,
      przywroconaWersja: null,
      utworzonoO: '2026-12-20T10:00:00Z',
    });
    http.expectOne('/api/v1/raporty/definicje/a1/historia').flush([wersja(3), wersja(2)]);
    await odswiez();
    przycisk('Przywróć')?.click();
    const req = http.expectOne('/api/v1/raporty/definicje/a1/przywroc');
    expect(req.request.body).toEqual({ numer: 2 });
    req.flush({ ...RAPORT, wersja: 4 });
    await odswiez();
    http.expectOne('/api/v1/raporty/definicje/a1/historia').flush([wersja(4), wersja(3)]);
  });
});
