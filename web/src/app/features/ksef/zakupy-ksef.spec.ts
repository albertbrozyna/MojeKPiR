import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import type { FakturaZakupuKsef, ImportKsef } from './ksef-model';
import { ZakupKsefKarta } from './zakup-ksef';
import { ZakupyKsef } from './zakupy-ksef';

const URL = '/api/v1/ksef/zakupy';

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

const akcja = (id: string, method: string, href: string, reszta = {}) => ({
  id,
  label: id,
  method,
  href,
  enabled: true,
  disabledReason: null,
  ...reszta,
});

const pole = (name: string, type: string, reszta = {}) => ({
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
  ...reszta,
});

const META = {
  ustawienia: [pole('automatyczny', 'bool'), pole('odDnia', 'date')],
  ukladUstawien: null,
  import: [pole('kategoria', 'enum', { options: [{ value: 'uslugi', label: 'Usługi' }] })],
  ukladImportu: null,
  pominiecie: [pole('powod', 'textarea')],
  ukladPominiecia: null,
  domyslnaKategoria: 'uslugi',
};

const LISTA = {
  columns: [{ name: 'status', options: [{ value: 'Wykryta', label: 'Do rozpatrzenia' }] }],
  filters: [],
  sorts: [],
};

function srodowisko() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { paramMap: convertToParamMap({ id: 'z1' }) } },
      },
    ],
  });
}

function klik(el: HTMLElement, tekst: string) {
  const b = Array.from(el.querySelectorAll('button')).find((x) => x.textContent?.trim() === tekst);
  expect(b, tekst).toBeDefined();
  b!.click();
}

describe('ZakupyKsef', () => {
  const STAN: ImportKsef = {
    wlaczone: true,
    atrapa: false,
    gotowe: true,
    srodowisko: 'Test',
    automatyczny: false,
    odDnia: '2026-12-01',
    interwalMinut: 60,
    domyslnaKategoria: null,
    wToku: false,
    nastepnyO: null,
    wstrzymanyDo: null,
    kompletneDo: null,
    kodBledu: null,
    blad: null,
    doRozpatrzenia: 3,
  };

  async function utworz(stan: Partial<ImportKsef> = {}) {
    srodowisko();
    const fixture = TestBed.createComponent(ZakupyKsef);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const odpowiedz = async (s: Partial<ImportKsef>) => {
      http.expectOne(`${URL}/metadane`).flush(META);
      http.expectOne({ method: 'GET', url: `${URL}/import` }).flush({
        data: { ...STAN, ...s },
        _actions: [
          akcja('uruchom', 'POST', `${URL}/import/uruchom`),
          akcja('ustaw', 'PUT', `${URL}/import`),
        ],
      });
      await ustal(fixture);
    };
    await odpowiedz(stan);
    return { fixture, http, odpowiedz, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje wyłączone pobieranie, symulator i ostatni błąd', async () => {
    const { el } = await utworz({ wlaczone: false, atrapa: true, blad: 'Limit żądań' });
    expect(el.textContent).toContain('wyłączone w konfiguracji');
    expect(el.textContent).toContain('symulatorem');
    expect(el.textContent).toContain('Limit żądań');
    expect(el.textContent).toContain('jeszcze nie pobierano');
  });

  it('zleca pobranie z kluczem idempotencji i pokazuje następny termin', async () => {
    const { el, http, fixture, odpowiedz } = await utworz();
    klik(el, 'uruchom');
    const z = http.expectOne({ method: 'POST', url: `${URL}/import/uruchom` });
    expect(z.request.headers.get('Idempotency-Key')).toBeTruthy();
    z.flush({});
    await ustal(fixture);
    await odpowiedz({ nastepnyO: '2026-12-20T10:00:00Z', automatyczny: true });
    expect(el.textContent).toContain('Pobieranie zlecone');
    expect(el.textContent).toContain('Następne pobranie');
    expect(el.textContent).toContain('co 60 min');
  });

  it('zapisuje ustawienia, a odmowę pokazuje bez utraty formularza', async () => {
    const { el, http, fixture, odpowiedz } = await utworz();
    klik(el, 'ustaw');
    await ustal(fixture);
    http.match((r) => r.url.includes('uklady')).forEach((r) => r.flush([]));
    el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    const odmowa = http.expectOne({ method: 'PUT', url: `${URL}/import` });
    expect(odmowa.request.body).toMatchObject({ odDnia: '2026-12-01' });
    odmowa.flush({ detail: 'Trwa pobieranie.' }, { status: 422, statusText: 'x' });
    await ustal(fixture);
    expect(el.textContent).toContain('Trwa pobieranie.');
    el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    http.expectOne({ method: 'PUT', url: `${URL}/import` }).flush({});
    await ustal(fixture);
    await odpowiedz({});
    expect(el.textContent).toContain('Ustawienia pobierania zapisane');
    expect(el.querySelector('mkp-dynamic-form')).toBeNull();
  });
});

describe('ZakupKsefKarta', () => {
  const FAKTURA: FakturaZakupuKsef = {
    id: 'z1',
    srodowisko: 'Test',
    status: 'Wykryta',
    numerKsef: 'NR-KSEF',
    numerFaktury: 'FS/1',
    dataWystawienia: '2026-12-10',
    dataNadania: '2026-12-10T10:00:00Z',
    sprzedawcaNip: '5265877635',
    sprzedawcaNazwa: 'Dostawca',
    netto: '100.00',
    vat: '23.00',
    brutto: '123.00',
    waluta: 'PLN',
    statusPliku: 'Pobrany',
    problem: null,
    dokumentId: null,
    powiazana: false,
    powod: null,
    wprowadzonyDokumentId: null,
  };

  async function utworz(faktura: Partial<FakturaZakupuKsef> = {}) {
    srodowisko();
    const fixture = TestBed.createComponent(ZakupKsefKarta);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const odpowiedz = async (f: Partial<FakturaZakupuKsef>) => {
      http.expectOne(`${URL}/metadane-listy`).flush(LISTA);
      http.expectOne(`${URL}/metadane?id=z1`).flush(META);
      http.expectOne({ method: 'GET', url: `${URL}/z1` }).flush({
        data: { ...FAKTURA, ...f },
        _actions: [
          akcja('importuj', 'POST', `${URL}/z1/importuj`),
          akcja('pomin', 'POST', `${URL}/z1/pomin`),
        ],
      });
      await ustal(fixture);
    };
    await odpowiedz(faktura);
    return { fixture, http, odpowiedz, el: fixture.nativeElement as HTMLElement };
  }

  it('importuje z domyślną kategorią i pokazuje uwagi oraz dokument', async () => {
    const { el, http, fixture, odpowiedz } = await utworz();
    expect(el.textContent).toContain('Do rozpatrzenia');
    klik(el, 'importuj');
    await ustal(fixture);
    http.match((r) => r.url.includes('uklady')).forEach((r) => r.flush([]));
    el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    const z = http.expectOne({ method: 'POST', url: `${URL}/z1/importuj` });
    expect(z.request.body).toMatchObject({ kategoria: 'uslugi' });
    z.flush({
      dokumentId: 'd1',
      powiazana: false,
      nowyKontrahent: true,
      uwagi: [{ kod: 'nowy_kontrahent', komunikat: 'Założono kartę dostawcy' }],
    });
    await ustal(fixture);
    await odpowiedz({ status: 'Zaimportowana', dokumentId: 'd1' });
    expect(el.textContent).toContain('Utworzono szkic');
    expect(el.textContent).toContain('Założono kartę dostawcy');
    expect(el.querySelector('a[href="/zakupy/d1"]')).not.toBeNull();
  });

  it('wiąże od razu z dokumentem wprowadzonym wcześniej', async () => {
    const { el, http, fixture, odpowiedz } = await utworz({ wprowadzonyDokumentId: 'd9' });
    expect(el.textContent).toContain('jest już w zakupach');
    klik(el, 'importuj');
    http
      .expectOne({ method: 'POST', url: `${URL}/z1/importuj` })
      .flush({ dokumentId: 'd9', powiazana: true, nowyKontrahent: false, uwagi: [] });
    await ustal(fixture);
    await odpowiedz({ status: 'Zaimportowana', dokumentId: 'd9' });
    expect(el.textContent).toContain('Powiązano z istniejącym');
  });

  it('błąd pominięcia zostaje przy formularzu', async () => {
    const { el, http, fixture } = await utworz();
    klik(el, 'pomin');
    await ustal(fixture);
    http.match((r) => r.url.includes('uklady')).forEach((r) => r.flush([]));
    el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    http
      .expectOne({ method: 'POST', url: `${URL}/z1/pomin` })
      .flush({ title: 'x', errors: { powod: ['Podaj powód'] } }, { status: 400, statusText: 'x' });
    await ustal(fixture);
    expect(el.textContent).toContain('Podaj powód');
  });
});
