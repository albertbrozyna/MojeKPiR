import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import type { PolaczenieKsef, SprawdzenieKsef, WysylkaKsef, ZakupZKsef } from './ksef-model';
import { PolaczenieKsefPanel } from './polaczenie-ksef';
import { WysylkaKsefKarta } from './wysylka-ksef';
import { SprawdzenieKsefPanel } from './sprawdzenie-ksef';
import { WczytajZKsef } from './wczytaj-z-ksef';

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

describe('SprawdzenieKsefPanel', () => {
  const ADRES = '/api/v1/faktury/f1/ksef';

  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(SprawdzenieKsefPanel);
    fixture.componentRef.setInput('adres', ADRES);
    fixture.detectChanges();
    return {
      fixture,
      http: TestBed.inject(HttpTestingController),
      el: fixture.nativeElement as HTMLElement,
    };
  }

  const GOTOWA: SprawdzenieKsef = {
    struktura: 'FA (3)',
    gotowa: true,
    problemy: [],
    bledyPliku: [],
    obowiazek: { progSprzedazyRoku: null, rokProgu: null, progSprzedazyMiesiaca: '10000' },
  };

  it('pokazuje gotową fakturę i próg sprzedaży poza KSeF', async () => {
    const { fixture, http, el } = utworz();
    http.expectOne(ADRES).flush(GOTOWA);
    await ustal(fixture);
    expect(el.textContent).toContain('spełniają wymogi struktury');
    expect(el.textContent).toContain('10000 zł');
    expect(el.querySelector('.blad')).toBeNull();
    let zamknieto = false;
    fixture.componentInstance.zamknij.subscribe(() => (zamknieto = true));
    el.querySelector('button')!.click();
    expect(zamknieto).toBe(true);
  });

  it('pokazuje braki i błędy pliku, a błąd serwera jako alert', async () => {
    const { fixture, http, el } = utworz();
    http.expectOne(ADRES).flush({
      ...GOTOWA,
      gotowa: false,
      problemy: [
        { kod: 'nabywca_nip', komunikat: 'Brak NIP nabywcy', blokuje: true },
        { kod: 'szkic', komunikat: 'To szkic', blokuje: false },
      ],
      bledyPliku: [{ kod: 'schemat', komunikat: 'Zła data', linia: 3, pozycja: 1, element: 'P_1' }],
      obowiazek: { progSprzedazyRoku: '200000000', rokProgu: 2024, progSprzedazyMiesiaca: null },
    });
    await ustal(fixture);
    const bledy = [...el.querySelectorAll('li.blad')].map((x) =>
      x.textContent!.replace(/\s+/g, ' ').trim(),
    );
    expect(bledy).toEqual(['Brak NIP nabywcy', 'Zła data (P_1)']);
    expect(el.textContent).toContain('2024');

    fixture.componentRef.setInput('adres', '/api/v1/faktury/f2/ksef');
    fixture.detectChanges();
    http
      .expectOne('/api/v1/faktury/f2/ksef')
      .flush({ title: 'Nie znaleziono' }, { status: 404, statusText: 'Not Found' });
    await ustal(fixture);
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Nie znaleziono');
  });
});

describe('WczytajZKsef', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(WczytajZKsef);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const wybierz = (plik: File) => {
      const pole = el.querySelector<HTMLInputElement>('[data-testid=plik-ksef]')!;
      Object.defineProperty(pole, 'files', { value: [plik], configurable: true });
      pole.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    };
    return { fixture, el, wybierz, http: TestBed.inject(HttpTestingController) };
  }

  const WYNIK: ZakupZKsef = {
    struktura: 'FA (3)',
    typ: 'FZ',
    dane: { numerObcy: 'FV/1', pozycje: [] },
    bruttoFaktury: '123.00',
    uwagi: [{ kod: 'inny_nabywca', komunikat: 'Inny nabywca' }],
    bledyPliku: [
      { kod: 'bom', komunikat: 'Plik ma BOM', linia: null, pozycja: null, element: null },
    ],
  };

  it('wysyła numer przed plikiem i przekazuje odczytane dane', async () => {
    const { fixture, el, wybierz, http } = utworz();
    const przycisk = el.querySelector('button')!;
    expect(przycisk.disabled).toBe(true);
    const numer = el.querySelector<HTMLInputElement>('[data-testid=numer-ksef]')!;
    numer.value = ' N-1 ';
    numer.dispatchEvent(new Event('input'));
    wybierz(new File(['<a/>'], 'f.xml'));
    const odczytane: ZakupZKsef[] = [];
    fixture.componentInstance.wczytano.subscribe((w) => odczytane.push(w));
    przycisk.click();
    const zadanie = http.expectOne('/api/v1/zakupy/ksef/odczyt');
    const body = zadanie.request.body as FormData;
    expect([...body.keys()]).toEqual(['numerKsef', 'plik']);
    expect(body.get('numerKsef')).toBe('N-1');
    zadanie.flush(WYNIK);
    await ustal(fixture);
    expect(odczytane).toEqual([WYNIK]);
    expect(el.textContent).toContain('123.00');
    expect(el.textContent).toContain('Inny nabywca');
    expect(el.textContent).toContain('Plik ma BOM');
  });

  it('pokazuje powód odrzucenia pliku', async () => {
    const { fixture, el, wybierz, http } = utworz();
    wybierz(new File(['x'], 'f.xml'));
    el.querySelector('button')!.click();
    http
      .expectOne('/api/v1/zakupy/ksef/odczyt')
      .flush(
        { title: 'Błąd walidacji', errors: { plik: ['To nie jest plik XML faktury z KSeF.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await ustal(fixture);
    expect(el.textContent).toContain('To nie jest plik XML faktury z KSeF.');
    expect(el.querySelector('button')!.disabled).toBe(false);
  });
});

const akcja = (id: string, method: string, href: string, reszta = {}) => ({
  id,
  label: id,
  method,
  href,
  enabled: true,
  disabledReason: null,
  ...reszta,
});

function srodowisko(potwierdza = true) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(potwierdza) } },
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { paramMap: convertToParamMap({ id: 'w1' }) } },
      },
    ],
  });
}

function klik(el: HTMLElement, tekst: string) {
  const b = Array.from(el.querySelectorAll('button')).find((x) => x.textContent?.trim() === tekst);
  expect(b, tekst).toBeDefined();
  b!.click();
}

describe('PolaczenieKsefPanel', () => {
  const URL = '/api/v1/ksef/polaczenie';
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
    polaczenie: [
      pole('srodowisko', 'enum', { options: [{ value: 'Test', label: 'Testowe (TE)' }] }),
      pole('metoda', 'enum', { options: [{ value: 'Token', label: 'Token KSeF' }] }),
      pole('token', 'password'),
      pole('certyfikat', 'file'),
    ],
    ukladPolaczenia: null,
  };
  const STAN: PolaczenieKsef = {
    wlaczona: true,
    pobieranieWlaczone: false,
    atrapa: false,
    dozwoloneSrodowiska: ['Test'],
    skonfigurowane: true,
    srodowisko: 'Test',
    metoda: 'Token',
    nip: '5260250274',
    status: 'Dziala',
    opisBledu: null,
    podmiot: null,
    wazneDo: null,
  };
  const AKCJE = [
    akcja('konfiguruj', 'PUT', URL),
    akcja('testuj', 'POST', `${URL}/test`),
    akcja('wyslij_oczekujace', 'POST', '/api/v1/ksef/wyslij-oczekujace'),
    akcja('usun', 'DELETE', URL, { confirm: 'Usunąć?' }),
  ];

  async function utworz(stan: Partial<PolaczenieKsef> = {}) {
    srodowisko();
    const fixture = TestBed.createComponent(PolaczenieKsefPanel);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const odpowiedz = async (s: Partial<PolaczenieKsef>) => {
      http.expectOne('/api/v1/ksef/metadane').flush(META);
      http.expectOne({ method: 'GET', url: URL }).flush({
        data: { ...STAN, ...s },
        _actions: AKCJE,
      });
      await ustal(fixture);
    };
    await odpowiedz(stan);
    return { fixture, http, el: fixture.nativeElement as HTMLElement, odpowiedz };
  }

  it('ostrzega o środowisku testowym, symulatorze i wyłączonej wysyłce', async () => {
    const { el } = await utworz({ wlaczona: false, atrapa: true });
    expect(el.textContent).toContain('Testowe (TE)');
    expect(el.textContent).toContain('nie mają skutków prawnych');
    expect(el.textContent).toContain('wyłączone w konfiguracji');
    expect(el.textContent).toContain('symulatorem');
  });

  it('pokazuje przyczynę błędu połączenia', async () => {
    const { el } = await utworz({ status: 'Blad', opisBledu: 'Nieprawidłowy token.' });
    expect(el.querySelector('dd .blad')?.textContent).toContain('Nieprawidłowy token.');
  });

  it('zapisuje token z pola hasła i plik certyfikatu jako Base64, bez pokazywania wartości', async () => {
    const { el, http, fixture, odpowiedz } = await utworz();
    klik(el, 'konfiguruj');
    await ustal(fixture);
    http.match((r) => r.url.includes('uklady')).forEach((r) => r.flush([]));
    const token = el.querySelector<HTMLInputElement>('input[type=password]')!;
    expect(token.value).toBe('');
    token.value = 'sekret';
    token.dispatchEvent(new Event('input'));
    const plik = el.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(plik, 'files', { value: [new File(['abc'], 'c.pem')] });
    plik.dispatchEvent(new Event('change'));
    await ustal(fixture);
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await ustal(fixture);
    const zapis = http.expectOne({ method: 'PUT', url: URL });
    expect(zapis.request.body).toMatchObject({
      srodowisko: 'Test',
      metoda: 'Token',
      token: 'sekret',
      certyfikat: 'YWJj',
    });
    zapis.flush(STAN);
    await ustal(fixture);
    await odpowiedz({ status: 'Nowe' });
    expect(el.textContent).toContain('Połączenie zapisane');
    expect(el.textContent).not.toContain('sekret');
  });

  it('wysyła niewysłane faktury z podanego zakresu i wymienia pominięte', async () => {
    const { el, http, fixture } = await utworz();
    let odswiezen = 0;
    fixture.componentInstance.zlecono.subscribe(() => odswiezen++);
    klik(el, 'wyslij_oczekujace');
    await ustal(fixture);
    for (const [nazwa, wartosc] of [
      ['od', '2026-12-01'],
      ['do', '2026-12-31'],
    ]) {
      const i = el.querySelector<HTMLInputElement>(`input[name=${nazwa}]`)!;
      i.value = wartosc!;
      i.dispatchEvent(new Event('input'));
    }
    await ustal(fixture);
    el.querySelector('.zakres')!.dispatchEvent(new Event('submit'));
    const z = http.expectOne('/api/v1/ksef/wyslij-oczekujace');
    expect(z.request.body).toEqual({ od: '2026-12-01', do: '2026-12-31' });
    z.flush({
      zlecone: 2,
      pominiete: [{ fakturaId: 'f3', numer: 'FV/3', kod: 'x', powod: 'Brak NIP' }],
      wiecej: true,
    });
    await ustal(fixture);
    expect(el.textContent).toContain('faktur: 2');
    expect(el.textContent).toContain('Brak NIP');
    expect(el.textContent).toContain('wyślij ponownie');
    expect(odswiezen).toBe(1);
  });

  it('usuwa połączenie po potwierdzeniu, a błąd serwera pokazuje jako alert', async () => {
    const { el, http, fixture } = await utworz();
    klik(el, 'usun');
    await ustal(fixture);
    http
      .expectOne({ method: 'DELETE', url: URL })
      .flush({ detail: 'Trwają wysyłki.' }, { status: 422, statusText: 'x' });
    await ustal(fixture);
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Trwają wysyłki.');
  });
});

describe('WysylkaKsefKarta', () => {
  const URL = '/api/v1/ksef/wysylki';
  const WYSYLKA: WysylkaKsef = {
    id: 'w1',
    fakturaId: 'f1',
    numerFaktury: 'FV/1/2026',
    dataWystawienia: '2026-12-20',
    srodowisko: 'Test',
    status: 'Wstrzymana',
    numerKsef: null,
    dataNadania: null,
    offline: false,
    proby: 4,
    nastepnaProbaO: '2026-12-20T10:00:00Z',
    kodBledu: 500,
    blad: 'Błąd serwera',
    adresWeryfikacji: null,
  };
  const META = {
    columns: [{ name: 'status', options: [{ value: 'Przyjeta', label: 'Przyjęta' }] }],
    filters: [],
    sorts: [],
  };

  it('pokazuje błąd i po ponowieniu odświeża stan', async () => {
    srodowisko();
    const fixture = TestBed.createComponent(WysylkaKsefKarta);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const el = fixture.nativeElement as HTMLElement;
    const _actions = [akcja('ponow', 'POST', `${URL}/w1/ponow`, { confirm: 'Ponowić?' })];
    http.expectOne(`${URL}/metadane-listy`).flush(META);
    await ustal(fixture);
    http.expectOne(`${URL}/w1`).flush({ data: WYSYLKA, _actions });
    await ustal(fixture);
    expect(el.textContent).toContain('20.12.2026');
    expect(el.textContent).toContain('Błąd serwera');
    expect(el.textContent).toContain('Następna próba');
    klik(el, 'ponow');
    await ustal(fixture);
    http.expectOne({ method: 'POST', url: `${URL}/w1/ponow` }).flush({});
    await ustal(fixture);
    http.expectOne(`${URL}/w1`).flush({
      data: { ...WYSYLKA, status: 'Przyjeta', numerKsef: 'NR-KSEF', blad: null, proby: 0 },
      _actions: [],
    });
    await ustal(fixture);
    expect(el.textContent).toContain('Przyjęta');
    expect(el.textContent).toContain('NR-KSEF');
  });

  it('nieistniejąca wysyłka to komunikat', async () => {
    srodowisko();
    const fixture = TestBed.createComponent(WysylkaKsefKarta);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    http.expectOne(`${URL}/metadane-listy`).flush(META);
    await ustal(fixture);
    http.expectOne(`${URL}/w1`).flush({ detail: 'Nie ma.' }, { status: 404, statusText: 'x' });
    await ustal(fixture);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Nie ma.');
  });
});
