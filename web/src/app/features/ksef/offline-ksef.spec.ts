import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { FakturaOfflineKarta } from './faktura-offline';
import { FakturyOffline } from './faktury-offline';
import type { FakturaOfflineKsef, PropozycjaOfflineKsef, StanOfflineKsef } from './ksef-model';
import { WystawOffline } from './wystaw-offline';

const URL = '/api/v1/ksef/offline';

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

const LISTA = { columns: [], filters: [], sorts: [] };
const RODZAJE = [{ value: 'Awaria', label: 'Awaria KSeF' }];
const META = {
  faktury: LISTA,
  komunikaty: {
    columns: [
      { name: 'rodzaj', label: 'Rodzaj', type: 'enum', options: RODZAJE },
      { name: 'od', label: 'Od', type: 'date' },
      { name: 'do', label: 'Do', type: 'date' },
      { name: 'trwa', label: 'Trwa', type: 'bool' },
    ],
    filters: [],
    sorts: [],
  },
  certyfikat: [pole('haslo', 'text')],
  ukladCertyfikatu: null,
  komunikat: [pole('rodzaj', 'enum', { options: RODZAJE }), pole('podstawa', 'textarea')],
  ukladKomunikatu: null,
  koniecKomunikatu: [pole('do', 'text')],
  ukladKonca: null,
};
const STAN: StanOfflineKsef = {
  wlaczona: true,
  atrapa: true,
  srodowisko: 'Test',
  certyfikat: null,
  zdarzenie: null,
};
const KOMUNIKAT = {
  id: 'k1',
  rodzaj: 'Awaria',
  od: '2026-12-20',
  do: null,
  podstawa: 'BIP',
  trwa: true,
  uniewazniony: false,
};
const FAKTURA: FakturaOfflineKsef = {
  id: 'o1',
  fakturaId: 'f1',
  wysylkaId: 'w1',
  numerFaktury: 'FV/1',
  dataWystawienia: '2026-12-21',
  srodowisko: 'Test',
  tryb: 'Offline24',
  uzasadnienie: 'Brak internetu',
  status: 'Wystawiona',
  termin: '2026-12-22',
  poTerminie: false,
  wystawionoO: '2026-12-21T10:00:00Z',
  statusWysylki: 'Oczekuje',
  przeslanoO: null,
  numerKsef: null,
  kodBledu: null,
  blad: null,
  korektaTechniczna: false,
  ponowneDoslanie: false,
  adresFaktury: 'https://qr/invoice',
  adresCertyfikatu: 'https://qr/certificate',
};

const zapytaj = vi.fn();

function srodowisko() {
  zapytaj.mockReset().mockResolvedValue(true);
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: Potwierdzenie, useValue: { zapytaj } },
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { paramMap: convertToParamMap({ id: 'o1' }) } },
      },
    ],
  });
  return TestBed.inject(HttpTestingController);
}

function klik(el: HTMLElement, tekst: string) {
  const b = Array.from(el.querySelectorAll('button')).find((x) => x.textContent?.trim() === tekst);
  expect(b, tekst).toBeDefined();
  b!.click();
}

describe('FakturyOffline', () => {
  async function utworz(stan: Partial<StanOfflineKsef> = {}) {
    const http = srodowisko();
    const fixture = TestBed.createComponent(FakturyOffline);
    fixture.detectChanges();
    const odpowiedz = async (s: Partial<StanOfflineKsef>, komunikaty: unknown[] = [KOMUNIKAT]) => {
      http.expectOne(`${URL}/metadane`).flush(META);
      http.expectOne(`${URL}/stan`).flush({
        data: { ...STAN, ...s },
        _actions: [
          akcja('certyfikat', 'PUT', `${URL}/certyfikat`),
          akcja('usun_certyfikat', 'DELETE', `${URL}/certyfikat`, { confirm: 'Usunąć?' }),
          akcja('komunikat', 'POST', `${URL}/komunikaty`),
        ],
      });
      http.expectOne(`${URL}/komunikaty`).flush(komunikaty);
      await ustal(fixture);
    };
    await odpowiedz(stan);
    return { fixture, http, odpowiedz, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje brak certyfikatu, trwające zdarzenie i komunikaty wg metadanych', async () => {
    const { el } = await utworz({ zdarzenie: 'Awaria', wlaczona: false });
    expect(el.textContent).toContain('nie ma certyfikatu KSeF typu Offline');
    expect(el.textContent).toContain('zlecenie przesłania');
    expect(el.textContent).toContain('Wysyłanie do KSeF jest wyłączone');
    expect(el.textContent).toContain('Trwa: Awaria KSeF');
    const komorki = Array.from(el.querySelectorAll('table[aria-labelledby=komunikaty] td'));
    expect(komorki.slice(0, 4).map((x) => x.textContent?.trim())).toEqual([
      'Awaria KSeF',
      '20.12.2026',
      '',
      'tak',
    ]);
  });

  it('ostrzega o nieważnym certyfikacie i usuwa go po potwierdzeniu', async () => {
    const { el, http, odpowiedz, fixture } = await utworz({
      certyfikat: {
        numerSeryjny: '01AB',
        podmiot: 'Jan Kowalski',
        odcisk: 'x',
        wazneOd: null,
        wazneDo: '2026-12-01T00:00:00Z',
        wazny: false,
      },
    });
    expect(el.textContent).toContain('do 01.12.2026');
    expect(el.textContent).toContain('nieważny');
    klik(el, 'usun_certyfikat');
    await ustal(fixture);
    expect(zapytaj).toHaveBeenCalledWith('Usunąć?');
    http.expectOne({ method: 'DELETE', url: `${URL}/certyfikat` }).flush(null);
    await ustal(fixture);
    await odpowiedz({});
    expect(el.textContent).toContain('Zapisano.');
  });

  it('zapisuje certyfikat, a błąd serwera pokazuje przy formularzu', async () => {
    const { el, http, fixture } = await utworz();
    klik(el, 'certyfikat');
    fixture.detectChanges();
    klik(el, 'Zapisz');
    await ustal(fixture);
    http
      .expectOne({ method: 'PUT', url: `${URL}/certyfikat` })
      .flush(
        { title: 'Certyfikat wygasł.', code: 'ksef.certyfikat_wygasl' },
        { status: 400, statusText: 'x' },
      );
    await ustal(fixture);
    expect(el.textContent).toContain('Certyfikat wygasł.');
  });

  it('kończy komunikat przez akcję z serwera', async () => {
    const { el, http, fixture, odpowiedz } = await utworz();
    klik(el, 'Zmień');
    http.expectOne(`${URL}/komunikaty/k1`).flush({
      data: KOMUNIKAT,
      _actions: [akcja('zakoncz', 'POST', `${URL}/komunikaty/k1/zakoncz`)],
    });
    await ustal(fixture);
    klik(el, 'zakoncz');
    fixture.detectChanges();
    klik(el, 'Zapisz');
    await ustal(fixture);
    http.expectOne({ method: 'POST', url: `${URL}/komunikaty/k1/zakoncz` }).flush(KOMUNIKAT);
    await ustal(fixture);
    await odpowiedz({}, []);
    expect(el.textContent).toContain('Brak zapisanych komunikatów.');
  });
});

describe('FakturaOfflineKarta', () => {
  async function utworz(f: Partial<FakturaOfflineKsef>, akcje: unknown[] = []) {
    const http = srodowisko();
    const fixture = TestBed.createComponent(FakturaOfflineKarta);
    fixture.detectChanges();
    http.expectOne(`${URL}/metadane-listy`).flush({
      ...LISTA,
      columns: [{ name: 'status', options: [{ value: 'Wystawiona', label: 'Czeka' }] }],
    });
    await ustal(fixture);
    http.expectOne(`${URL}/o1`).flush({ data: { ...FAKTURA, ...f }, _actions: akcje });
    await ustal(fixture);
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje termin, oba kody i zleca korektę techniczną po potwierdzeniu', async () => {
    const { el, http, fixture } = await utworz({ poTerminie: true }, [
      akcja('korekta_techniczna', 'POST', `${URL}/o1/korekta-techniczna`, { confirm: 'Na pewno?' }),
    ]);
    for (const t of ['Czeka', '22.12.2026', '(po terminie)', 'https://qr/certificate']) {
      expect(el.textContent).toContain(t);
    }
    klik(el, 'korekta_techniczna');
    await ustal(fixture);
    expect(zapytaj).toHaveBeenCalledWith('Na pewno?');
    http.expectOne({ method: 'POST', url: `${URL}/o1/korekta-techniczna` }).flush(FAKTURA);
    await ustal(fixture);
    http.expectOne(`${URL}/o1`).flush({ data: FAKTURA, _actions: [] });
  });

  it('wyjaśnia zwolnienie podczas awarii całkowitej', async () => {
    const { el } = await utworz({ status: 'Zwolniona', termin: null });
    expect(el.textContent).toContain('Program jej nie wyśle');
  });
});

describe('WystawOffline', () => {
  const PROPOZYCJA: PropozycjaOfflineKsef = {
    srodowisko: 'Test',
    przeszkoda: null,
    kodPrzeszkody: null,
    zalecany: 'Offline24',
    tryby: [{ tryb: 'Offline24', podstawa: 'art. 106nda', termin: '2026-12-22', komunikat: null }],
    pola: [
      pole('tryb', 'enum', {
        options: [
          { value: 'Offline24', label: 'Offline24' },
          { value: 'Awaria', label: 'Tryb awaryjny' },
        ],
      }),
      pole('uzasadnienie', 'textarea'),
    ] as unknown as PropozycjaOfflineKsef['pola'],
    uklad: null,
  };

  async function utworz(p: Partial<PropozycjaOfflineKsef> = {}) {
    const http = srodowisko();
    const fixture = TestBed.createComponent(WystawOffline);
    fixture.componentRef.setInput('fakturaId', 'f1');
    fixture.detectChanges();
    http.expectOne('/api/v1/faktury/f1/ksef/offline').flush({ ...PROPOZYCJA, ...p });
    await ustal(fixture);
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('uprzedza o zleceniu i powtarza próbę tym samym kluczem idempotencji', async () => {
    const { el, http, fixture } = await utworz();
    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    expect(el.textContent).toContain('zlecenie przesłania faktury do KSeF');
    expect(el.textContent).toContain('termin przesłania 22.12.2026');
    expect(el.textContent).not.toContain('Tryb awaryjny');
    const klucze: (string | null)[] = [];
    for (const udane of [false, true]) {
      klik(el, 'Wystaw offline i zleć przesłanie');
      await ustal(fixture);
      const z = http.expectOne('/api/v1/faktury/f1/ksef/wystaw-offline');
      expect(z.request.body.tryb).toBe('Offline24');
      klucze.push(z.request.headers.get('Idempotency-Key'));
      z.flush(udane ? FAKTURA : null, udane ? {} : { status: 503, statusText: 'x' });
      await ustal(fixture);
    }
    expect(klucze[0]).toBeTruthy();
    expect(klucze[0]).toBe(klucze[1]);
    expect(nawigacja).toHaveBeenCalledWith(['/ksef/offline', 'o1']);
  });

  it('pokazuje przeszkodę zamiast formularza', async () => {
    const { el } = await utworz({ przeszkoda: 'Dodaj certyfikat.', tryby: [] });
    expect(el.textContent).toContain('Dodaj certyfikat.');
    expect(el.querySelector('mkp-dynamic-form')).toBeNull();
  });
});
