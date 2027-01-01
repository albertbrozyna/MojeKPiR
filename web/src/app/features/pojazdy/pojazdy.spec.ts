import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { zakresMiesiaca } from './ewidencja-przebiegu';
import { Pojazd } from './pojazd';
import { SzablonZakupu } from '../zakupy/zakup-formularz';

const tick = () => new Promise<void>((r) => setTimeout(r));
const API = '/api/v1/pojazdy';

function pole(name: string, type: TypPola, required = false): MetadanePola {
  return {
    name,
    type,
    label: name,
    order: 1,
    section: null,
    required,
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
  };
}

const formularz = (...pola: MetadanePola[]) => ({ pola, uklad: null });
const META = {
  karta: formularz(pole('marka', 'text', true)),
  sposob: formularz(pole('od', 'date')),
  vat26: formularz(pole('data', 'date')),
  wycofanie: formularz(pole('data', 'date')),
  zamkniecie: formularz(
    pole('rok', 'integer'),
    pole('miesiac', 'integer'),
    pole('licznik', 'integer'),
  ),
  otwarcie: formularz(pole('powod', 'textarea')),
  przejazd: formularz(pole('cel', 'text')),
  leasing: formularz(pole('numer', 'text'), pole('wykup', 'money')),
};

const akcja = (id: string, method: string, sufiks = '', reszta = {}) => ({
  id,
  label: `Akcja ${id}`,
  method,
  href: `${API}/p1${sufiks}`,
  enabled: true,
  disabledReason: null,
  ...reszta,
});

const KARTA = {
  data: {
    id: 'p1',
    nazwa: 'Skoda Octavia (WA12345)',
    marka: 'Skoda',
    sposobEtykieta: 'Wyłącznie w działalności',
    dataDo: null,
    ewidencja: true,
    doZamkniecia: { od: '2026-11-01', do: '2026-11-30', licznikOd: 1000, licznikWgWpisow: 1170 },
    okresy: [
      {
        od: '2026-11-01',
        sposob: 'Wylaczny',
        sposobEtykieta: 'Wyłącznie',
        podstawaEtykieta: 'Ewidencja',
        ewidencja: true,
        licznikOd: 1000,
        terminVat26: '2026-12-28',
        vat26: null,
      },
    ],
    zamkniecia: [],
    wydatki: [
      {
        kod: 'leasing',
        etykieta: 'Leasing',
        podstawa: 'art. 23',
        procentVat: '50',
        procentKup: '100',
        limit: '100000',
        wartosc: '200000',
        uwaga: null,
      },
    ],
    ostrzezenia: ['Złóż VAT-26'],
  },
  _actions: [
    akcja('wpis', 'POST', '/przebieg'),
    akcja('zamknij', 'POST', '/przebieg/zamknij'),
    akcja('usun', 'DELETE', '', { confirm: 'Usunąć?' }),
  ],
};

const ROZLICZENIE = {
  rok: 2026,
  wydatki: [
    {
      dokumentId: 'z1',
      numer: 'FV 1',
      data: '2026-11-10',
      rodzaj: 'Paliwo',
      vatOdliczony: '11.50',
      kwota: '111.50',
      koszt: '83.63',
      pozaKosztem: '27.87',
    },
  ],
  odpisy: [{ rok: 2026, miesiac: 11, kwota: '4000.00', koszt: '1666.67', pozaKosztem: '2333.33' }],
  vatOdliczony: '11.50',
  kwota: '4111.50',
  koszt: '1750.30',
  pozaKosztem: '2361.20',
};

const KOREKTY = {
  dotyczy: true,
  uwagi: [],
  pozycje: [
    {
      miesiac: '2026-11',
      procentPrzed: '50',
      procentPo: '100',
      pozostaloMiesiecy: 50,
      okresMiesiecy: 60,
      sprzedaz: false,
      kwota: '9583.33',
      ujeto: '0',
      doUjecia: '9583.33',
    },
  ],
};

const WPIS = { id: 'w1', numer: 1, data: '2026-11-05', cel: 'Klient', km: 170, zamkniety: false };

const przycisk = (el: HTMLElement, tekst: string) =>
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === tekst);

describe('Pojazdy (10b)', () => {
  let http: HttpTestingController;

  function ustaw(id: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}) } },
        },
        { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(true) } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Pojazd);
    fixture.detectChanges();
    return fixture;
  }

  async function wczytaj(fixture: ReturnType<typeof ustaw>) {
    http.expectOne(`${API}/metadane`).flush(META);
    await tick();
    http.expectOne(`${API}/p1`).flush(KARTA);
    await tick();
    http.expectOne((r) => r.url === `${API}/p1/rozliczenie`).flush(ROZLICZENIE);
    await tick();
    fixture.detectChanges();
    http.match(`${API}/przebieg/metadane-listy`).forEach((r) =>
      r.flush({
        columns: [{ name: 'cel', label: 'Cel', type: 'text' }],
        filters: [],
        sorts: [],
      }),
    );
    const przebieg = http.expectOne((r) => r.url === `${API}/p1/przebieg` && r.method === 'GET');
    http.expectOne(`${API}/p1/korekty-vat`).flush(KOREKTY);
    expect(przebieg.request.params.get('dataOd')).toBe('2026-11-01');
    expect(przebieg.request.params.get('dataDo')).toBe('2026-11-30');
    przebieg.flush({ wpisy: [WPIS], km: 170 });
    await tick();
    fixture.detectChanges();
  }

  it('zakres miesiąca obejmuje rok przestępny', () => {
    expect(zakresMiesiaca('2028-02')).toEqual({ od: '2028-02-01', do: '2028-02-29' });
    expect(zakresMiesiaca('2026-12')).toEqual({ od: '2026-12-01', do: '2026-12-31' });
  });

  it('karta pokazuje zasady, ostrzeżenia, wpisy i rozliczenie', async () => {
    const fixture = ustaw('p1');
    await wczytaj(fixture);
    const tekst = (fixture.nativeElement as HTMLElement).textContent ?? '';
    for (const t of [
      '100\u00a0000,00\u00a0PLN / 200\u00a0000,00\u00a0PLN',
      'Złóż VAT-26',
      '28.12.2026',
      'Klient',
      '27,87',
      '1170',
    ]) {
      expect(tekst).toContain(t);
    }
  });

  it('korektę VAT można dodać do ewidencji tylko raz', async () => {
    const fixture = ustaw('p1');
    await wczytaj(fixture);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('50 / 60');
    przycisk(el, 'Dodaj do ewidencji VAT')!.click();
    await tick();
    const post = http.expectOne({ method: 'POST', url: `${API}/p1/korekty-vat` });
    expect(post.request.body).toEqual({ miesiac: '2026-11' });
    post.flush({
      ...KOREKTY,
      pozycje: [{ ...KOREKTY.pozycje[0], ujeto: '9583.33', doUjecia: '0' }],
    });
    await tick();
    fixture.detectChanges();
    expect(przycisk(el, 'Dodaj do ewidencji VAT')).toBeUndefined();
    expect(el.textContent).toContain('ujęta');
  });

  it('umowa leasingu: harmonogram na karcie, zmiana z wypełnionego formularza i usunięcie bez opuszczania karty', async () => {
    const fixture = ustaw('p1');
    http.expectOne(`${API}/metadane`).flush(META);
    await tick();
    http.expectOne(`${API}/p1`).flush({
      data: { ...KARTA.data, leasing: true },
      _actions: [akcja('leasing', 'PUT', '/leasing'), akcja('usun-leasing', 'DELETE', '/leasing')],
    });
    await tick();
    http.expectOne(`${API}/p1/leasing`).flush({
      umowa: { numer: 'L/7', stawkaVatProc: '23.00', finansujacy: 'Leasing SA', wykup: '36000.00' },
      oprocentowanieProc: '7.25',
      sumaOplat: '198000.00',
      sumaOdsetek: '18000.00',
      sumaKosztow: '98000.00',
      uwagi: ['Wykup to osobny zakup'],
      oplaty: [
        {
          rodzaj: 'Rata',
          etykieta: 'rata 1 z 36',
          termin: '2026-11-10',
          kapital: '3021.25',
          odsetki: '978.75',
          netto: '4000.00',
          vatKapital: '694.89',
          vatOdsetki: '225.11',
          brutto: '4920.00',
          koszt: '2600.11',
        },
        {
          rodzaj: 'Wykup',
          etykieta: 'wykup',
          termin: '2029-10-10',
          kapital: '36000.00',
          odsetki: '0.00',
          netto: '36000.00',
          vatKapital: '8280.00',
          vatOdsetki: '0.00',
          brutto: '44280.00',
          koszt: null,
        },
      ],
    });
    await tick();
    http.expectOne((r) => r.url === `${API}/p1/rozliczenie`).flush(ROZLICZENIE);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    for (const t of ['7.25% rocznie', 'rata 1 z 36', '10.11.2026', '978,75', 'osobny zakup']) {
      expect(el.textContent).toContain(t);
    }

    przycisk(el, 'Akcja leasing')!.click();
    await tick();
    fixture.detectChanges();
    el.querySelector('.operacja form')!.dispatchEvent(new Event('submit'));
    await tick();
    const put = http.expectOne({ method: 'PUT', url: `${API}/p1/leasing` });
    expect(put.request.body).toMatchObject({ numer: 'L/7' });
    put.flush({}, { status: 500, statusText: 'x' });
    await tick();
    fixture.detectChanges();

    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const faktury = [...el.querySelectorAll('button')].filter((b) =>
      b.textContent?.includes('Wpisz fakturę'),
    );
    expect(faktury.length).toBe(1);
    faktury[0]!.click();
    const stan = nawigacja.mock.calls[0]?.[1]?.state?.['szablonZakupu'] as SzablonZakupu;
    expect(stan?.naglowek).toEqual({ terminPlatnosci: '2026-11-10' });
    expect(stan?.pozycje).toMatchObject([
      {
        opis: 'Leasing L/7, rata 1 z 36 – kapitał',
        netto: '3021.25',
        vat: '694.89',
        stawkaVat: '23',
        przypisanie: { obiektId: 'p1', wydatek: 'pojazd.leasing_kapital' },
      },
      { netto: '978.75', vat: '225.11', przypisanie: { wydatek: 'pojazd.leasing_odsetki' } },
    ]);
    nawigacja.mockClear();

    przycisk(el, 'Akcja usun-leasing')!.click();
    await tick();
    http.expectOne({ method: 'DELETE', url: `${API}/p1/leasing` }).flush(null);
    await tick();
    http.expectOne(`${API}/metadane`);
    expect(nawigacja).not.toHaveBeenCalled();
  });

  it('zamknięcie miesiąca podpowiada licznik i wysyła dane pod adres akcji', async () => {
    const fixture = ustaw('p1');
    await wczytaj(fixture);
    const el = fixture.nativeElement as HTMLElement;
    przycisk(el, 'Akcja zamknij')!.click();
    await tick();
    fixture.detectChanges();
    el.querySelector('.operacja form')!.dispatchEvent(new Event('submit'));
    await tick();
    const post = http.expectOne(`${API}/p1/przebieg/zamknij`);
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual({ rok: 2026, miesiac: 11, licznik: 1170 });
    post.flush(
      { code: 'pojazd.licznik_niezgodny', title: 'Licznik nie zgadza się' },
      { status: 422, statusText: 'x' },
    );
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Licznik nie zgadza się');
  });

  it('usunięcie po potwierdzeniu wraca do listy', async () => {
    const fixture = ustaw('p1');
    await wczytaj(fixture);
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    przycisk(fixture.nativeElement as HTMLElement, 'Akcja usun')!.click();
    await tick();
    http.expectOne((r) => r.method === 'DELETE' && r.url === `${API}/p1`).flush(null);
    await tick();
    expect(nawigacja).toHaveBeenCalledWith(['/pojazdy']);
  });

  it('usunięcie wpisu odświeża kartę', async () => {
    const fixture = ustaw('p1');
    await wczytaj(fixture);
    przycisk(fixture.nativeElement as HTMLElement, 'Usuń')!.click();
    await tick();
    http.expectOne((r) => r.method === 'DELETE' && r.url === `${API}/p1/przebieg/w1`).flush(null);
    await tick();
    http.expectOne(`${API}/metadane`);
  });

  it('nowy pojazd zapisuje się i otwiera kartę', async () => {
    const fixture = ustaw(null);
    http.expectOne(`${API}/metadane`).flush(META);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const marka = el.querySelector<HTMLInputElement>('.operacja input')!;
    marka.value = 'Skoda';
    marka.dispatchEvent(new Event('input'));
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    el.querySelector('.operacja form')!.dispatchEvent(new Event('submit'));
    await tick();
    const post = http.expectOne(API);
    expect(post.request.body).toEqual({ marka: 'Skoda' });
    expect(post.request.headers.has('Idempotency-Key')).toBe(true);
    post.flush({ id: 'p2' });
    await tick();
    expect(nawigacja).toHaveBeenCalledWith(['/pojazdy', 'p2']);
  });
});
