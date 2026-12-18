import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PodatnikSekcja } from './podatnik-sekcja';

async function stabilnie(f: { whenStable(): Promise<unknown>; detectChanges(): void }) {
  await new Promise((r) => setTimeout(r));
  await f.whenStable();
  f.detectChanges();
}

const BAZA = {
  section: null,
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

const META = {
  pola: [
    {
      ...BAZA,
      name: 'imiePierwsze',
      type: 'text',
      label: 'Pierwsze imię',
      order: 10,
      required: true,
    },
    { ...BAZA, name: 'kodUrzedu', type: 'text', label: 'Kod urzędu', order: 40, required: true },
  ],
  uklad: null,
};

const DANE = {
  imiePierwsze: 'Jan',
  nazwisko: 'Kowalski',
  dataUrodzenia: '1980-05-10',
  kodUrzedu: '1435',
  kodUrzeduOd: '2027-01-01',
  historiaKodowUrzedu: [
    { obowiazujeOd: '2026-01-01', kod: '1471' },
    { obowiazujeOd: '2027-01-01', kod: '1435' },
  ],
  kompletne: true,
};

describe('PodatnikSekcja', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pokazuje formularz z metadanych i historię kodu urzędu, zapisuje PUT', async () => {
    const f = TestBed.createComponent(PodatnikSekcja);
    f.detectChanges();
    http.expectOne('/api/v1/firma/podatnik/metadane-formularza').flush(META);
    http.expectOne('/api/v1/firma/podatnik').flush(DANE);
    await stabilnie(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Dane podatnika');
    expect(el.textContent).toContain('1471');
    expect(el.querySelector('mkp-dostosuj-widok')).not.toBeNull();

    const sekcja = f.componentInstance as unknown as {
      zapisz(p: Record<string, unknown>): Promise<void>;
    };
    const zapis = sekcja.zapisz({ imiePierwsze: 'Jan', kodUrzedu: '1435' });
    const put = http.expectOne((r) => r.method === 'PUT' && r.url === '/api/v1/firma/podatnik');
    expect(put.request.body).toEqual({ imiePierwsze: 'Jan', kodUrzedu: '1435' });
    put.flush(DANE);
    await zapis;
    await stabilnie(f);
    expect(el.textContent).toContain('Zapisano.');
  });

  it('bez uprawnienia (403) sekcja jest ukryta', async () => {
    const f = TestBed.createComponent(PodatnikSekcja);
    f.detectChanges();
    http
      .expectOne('/api/v1/firma/podatnik/metadane-formularza')
      .flush({}, { status: 403, statusText: 'Forbidden' });
    http.expectOne('/api/v1/firma/podatnik').flush({}, { status: 403, statusText: 'Forbidden' });
    await stabilnie(f);
    expect((f.nativeElement as HTMLElement).textContent?.trim()).toBe('');
  });
});
