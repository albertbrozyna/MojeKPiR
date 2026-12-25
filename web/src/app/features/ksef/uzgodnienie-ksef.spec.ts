import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import type { RoznicaKsef, UzgodnienieKsef } from './ksef-model';
import { RoznicaKsefKarta } from './roznica-ksef';
import { UzgodnienieZKsef, dniMiesiaca, przesunMiesiac } from './uzgodnienie-ksef';

const URL = '/api/v1/ksef/uzgodnienie';
const IMPORT = '/api/v1/ksef/sprzedaz/import';

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

const akcja = (id: string, method: string, href: string) => ({
  id,
  label: id,
  method,
  href,
  enabled: true,
  disabledReason: null,
});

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

const META = {
  wyjasnienie: [pole('uzasadnienie', 'textarea')],
  ukladWyjasnienia: null,
  importSprzedazy: [pole('odDnia', 'date')],
  ukladImportuSprzedazy: null,
};

const LISTA = {
  columns: [{ name: 'stan', options: [{ value: 'Otwarta', label: 'Do załatwienia' }] }],
  filters: [],
  sorts: [],
};

function srodowisko(params: Record<string, string>) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap(params) } } },
    ],
  });
}

function klik(el: HTMLElement, tekst: string) {
  const b = Array.from(el.querySelectorAll('button')).find((x) => x.textContent?.trim() === tekst);
  expect(b, tekst).toBeDefined();
  b!.click();
}

describe('okres uzgodnienia', () => {
  it('liczy dni miesiąca i przesuwa przez granicę roku', () => {
    expect(dniMiesiaca('2028-02')).toEqual({ od: '2028-02-01', do: '2028-02-29' });
    expect(dniMiesiaca('2026-12')).toEqual({ od: '2026-12-01', do: '2026-12-31' });
    expect(przesunMiesiac('2027-01', -1)).toBe('2026-12');
    expect(przesunMiesiac('2026-12', 1)).toBe('2027-01');
  });
});

describe('UzgodnienieZKsef', () => {
  const STRONA = {
    wProgramie: 4,
    wKsef: 3,
    bledy: 1,
    ostrzezenia: 0,
    informacje: 0,
    wyjasnione: 2,
    odDnia: null,
    kompletneDo: null,
    pelneDane: false,
    uwagi: ['Nie pobrano jeszcze listy'],
  };
  const DANE: UzgodnienieKsef = {
    od: '2026-12-01',
    do: '2026-12-31',
    srodowisko: 'Produkcja',
    polaczenie: true,
    stan: 'Roznice',
    sprzedaz: STRONA,
    zakupy: null,
    liczniki: [
      { regula: 'x', tytul: 'Faktura odrzucona', strona: 'Sprzedaz', otwarte: 1, wyjasnione: 2 },
    ],
  };

  async function utworz(dane: Partial<UzgodnienieKsef> = {}) {
    srodowisko({ miesiac: '2026-12' });
    const fixture = TestBed.createComponent(UzgodnienieZKsef);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const odpowiedz = async (d: Partial<UzgodnienieKsef>, od: string, doDnia: string) => {
      http
        .match((r) => r.url === `${URL}/metadane-listy`)
        .forEach((r) => {
          r.flush(LISTA);
        });
      http
        .expectOne(
          (r) =>
            r.url === `${URL}/podsumowanie` &&
            r.params.get('od') === od &&
            r.params.get('do') === doDnia,
        )
        .flush({ ...DANE, ...d });
      http.expectOne({ method: 'GET', url: IMPORT }).flush({
        data: { wlaczone: false, atrapa: false, automatyczny: false, interwalMinut: 60 },
        _actions: [akcja('uruchom', 'POST', `${IMPORT}/uruchom`), akcja('ustaw', 'PUT', IMPORT)],
      });
      http.expectOne(`${URL}/metadane`).flush(META);
      await ustal(fixture);
    };
    await odpowiedz(dane, '2026-12-01', '2026-12-31');
    return { fixture, http, odpowiedz, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje liczniki, brak danych z KSeF i tylko dostępną stronę', async () => {
    const { el, http } = await utworz();
    expect(el.textContent).toContain('Są różnice do załatwienia');
    expect(el.textContent).toContain('nie pobrano');
    expect(el.textContent).toContain('Sprzedaż: Nie pobrano jeszcze listy');
    expect(el.textContent).toContain('Faktura odrzucona: 1');
    expect(el.textContent).toContain('wyłączone w konfiguracji');
    expect(el.querySelectorAll('tbody th').length).toBe(1);
    http.expectOne(`${URL}?od=2026-12-01&do=2026-12-31`).flush({ items: [], nextCursor: null });
  });

  it('brak różnic przy niepełnych danych nie jest zgodnością', async () => {
    const { el } = await utworz({ stan: 'Niepelne', polaczenie: false });
    expect(el.textContent).toContain('danych z KSeF brakuje');
    expect(el.textContent).not.toContain('Wszystko się zgadza');
    expect(el.textContent).toContain('nie ma połączenia');
  });

  it('zmienia miesiąc i zleca pobranie sprzedaży', async () => {
    const { el, http, odpowiedz, fixture } = await utworz();
    klik(el, 'Następny miesiąc');
    await odpowiedz({ stan: 'Zgodne', liczniki: [] }, '2027-01-01', '2027-01-31');
    expect(el.textContent).toContain('Wszystko się zgadza');

    klik(el, 'uruchom');
    const zlecenie = http.expectOne(`${IMPORT}/uruchom`);
    expect(zlecenie.request.headers.has('Idempotency-Key')).toBe(true);
    zlecenie.flush({});
    await ustal(fixture);
    await odpowiedz({}, '2027-01-01', '2027-01-31');
    expect(el.textContent).toContain('Pobieranie zlecone');

    klik(el, 'ustaw');
    fixture.detectChanges();
    expect(el.querySelector('mkp-dynamic-form')).not.toBeNull();
  });
});

describe('RoznicaKsefKarta', () => {
  const ID = 'zakup_do_powiazania~k-1-2';
  const ROZNICA: RoznicaKsef = {
    id: ID,
    regula: 'zakup_do_powiazania',
    tytul: 'Faktura pasuje do dokumentu',
    coZrobic: 'Porównaj i powiąż.',
    strona: 'Zakupy',
    waga: 'Ostrzezenie',
    stan: 'Otwarta',
    zmieniona: true,
    data: '2026-12-10',
    numer: 'FS/1',
    numerKsef: 'K-1',
    kontrahent: 'Dostawca',
    kontrahentNip: '5265877635',
    kwota: '123.00',
    waluta: 'PLN',
    odcisk: 'abc',
    wartosci: [
      { pole: 'brutto', etykieta: 'Kwota brutto', typ: 'money', program: '120.00', ksef: '123.00' },
      { pole: 'data', etykieta: 'Data', typ: 'date', program: '2026-12-09', ksef: null },
    ],
    odnosniki: [{ kod: 'dokument', etykieta: 'Otwórz dokument', link: '/zakupy/d1' }],
    zakupKsefId: 'z1',
    dokumentId: 'd1',
    historia: [
      {
        id: 'h1',
        uzasadnienie: 'Rabat',
        kiedyO: '2026-12-11T10:00:00Z',
        cofnietoO: null,
        aktualne: false,
      },
    ],
  };

  async function utworz() {
    srodowisko({ id: ID });
    const fixture = TestBed.createComponent(RoznicaKsefKarta);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const odpowiedz = async (r: Partial<RoznicaKsef> = {}) => {
      http.expectOne(`${URL}/metadane-listy`).flush(LISTA);
      http.expectOne(`${URL}/metadane`).flush(META);
      http.expectOne({ method: 'GET', url: `${URL}/${ID}` }).flush({
        data: { ...ROZNICA, ...r },
        _actions: [
          akcja('powiaz', 'POST', '/api/v1/ksef/zakupy/z1/powiaz'),
          akcja('wyjasnij', 'POST', `${URL}/${ID}/wyjasnij`),
          akcja('cofnij', 'POST', `${URL}/${ID}/cofnij`),
        ],
      });
      await ustal(fixture);
    };
    await odpowiedz();
    return { fixture, http, odpowiedz, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje obie strony, wskazówkę, historię i powrót do miesiąca faktury', async () => {
    const { el } = await utworz();
    expect(el.querySelector('h1')?.textContent).toContain('Faktura pasuje do dokumentu');
    expect(el.textContent).toContain('dane się zmieniły');
    expect(el.textContent).toContain('Do załatwienia');
    expect(el.textContent).toContain('nieaktualne');
    const linki = Array.from(el.querySelectorAll('a')).map((a) => a.getAttribute('href'));
    expect(linki).toEqual(['/zakupy/d1', '/ksef/uzgodnienie/miesiac/2026-12']);
  });

  it('wyjaśnienie wysyła uzasadnienie razem z odciskiem obejrzanych danych', async () => {
    const { el, http, odpowiedz, fixture } = await utworz();
    klik(el, 'wyjasnij');
    fixture.detectChanges();
    const pole = el.querySelector('textarea')!;
    pole.value = 'Rabat';
    pole.dispatchEvent(new Event('input'));
    el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    const zadanie = http.expectOne(`${URL}/${ID}/wyjasnij`);
    expect(zadanie.request.body).toEqual({ uzasadnienie: 'Rabat', odcisk: 'abc' });
    zadanie.flush({});
    await ustal(fixture);
    await odpowiedz({ stan: 'Wyjasniona' });
    expect(el.querySelector('mkp-dynamic-form')).toBeNull();
  });

  it('powiązanie wysyła wskazany dokument i otwiera fakturę z KSeF', async () => {
    const { el, http, fixture } = await utworz();
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    klik(el, 'powiaz');
    const zadanie = http.expectOne('/api/v1/ksef/zakupy/z1/powiaz');
    expect(zadanie.request.body).toEqual({ dokumentId: 'd1' });
    zadanie.flush({});
    await ustal(fixture);
    expect(nawigacja).toHaveBeenCalledWith(['/ksef/zakupy', 'z1']);
  });
});
