import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { PlanAmortyzacji } from './plan-amortyzacji';
import { SrodekTrwalyKarta } from './srodek-trwaly';
import { SrodkiTrwaleJpk } from './srodki-trwale-jpk';
import { SrodkiTrwale, poprzedniMiesiac } from './srodki-trwale';

const tick = () => new Promise<void>((r) => setTimeout(r));

function pole(name: string, type: TypPola, reszta: Partial<MetadanePola> = {}): MetadanePola {
  return {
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
  };
}

const META = {
  naDzien: '2026-06-15',
  pola: [pole('nazwa', 'text', { required: true }), pole('wartoscPoczatkowa', 'money')],
  uklad: null,
  polaZwiekszenia: [pole('data', 'date'), pole('kwota', 'money'), pole('opis', 'text')],
  ukladZwiekszenia: null,
  polaZbycia: [pole('data', 'date'), pole('opis', 'text'), pole('przyczyna', 'text')],
  ukladZbycia: null,
  polaNaliczenia: [pole('rok', 'decimal'), pole('miesiac', 'decimal')],
  ukladNaliczenia: null,
  polaDanychEwidencji: [pole('sposobNabycia', 'text'), pole('numerKsef', 'text')],
  ukladDanychEwidencji: null,
};

const METODY = [
  {
    kod: 'jednorazowa_de_minimis',
    etykieta: 'Jednorazowa de minimis',
    jednostka: 'art. 22k ust. 7',
    algorytm: 'Jednorazowy',
    rodzaje: ['SrodekTrwaly'],
    stawkaZWykazu: false,
    maksWspolczynnik: '1',
    warianty: [],
    wymaganeOswiadczenia: [{ kod: 'pomoc_de_minimis', etykieta: 'Pomoc de minimis' }],
    minWartosc: null,
    maksWartosc: null,
  },
];

const SRODEK = {
  id: 's1',
  numerInwentarzowy: 'ST/1',
  nazwa: 'Laptop',
  oswiadczenia: [],
  wartosc: '3600.00',
  umorzenie: '0.00',
  wartoscNetto: '3600.00',
  stawkaProc: '30',
  pierwszyOdpis: '2026-04-01',
  zmiany: [],
  odpisy: [],
  plan: [
    {
      rok: 2026,
      miesiac: 4,
      kwota: '90.00',
      umorzenie: '90.00',
      wartoscNetto: '3510.00',
      rokKsiegowania: 2026,
      miesiacKsiegowania: 4,
      zaksiegowano: true,
    },
  ],
};

const przycisk = (el: HTMLElement, tekst: string) =>
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === tekst);

function konfiguruj(id: string | null) {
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
  return TestBed.inject(HttpTestingController);
}

describe('SrodkiTrwale', () => {
  it('domyślnie nalicza za poprzedni miesiąc', () => {
    expect(poprzedniMiesiac(new Date(2026, 0, 10))).toEqual({ rok: '2025', miesiac: '12' });
    expect(poprzedniMiesiac(new Date(2026, 5, 10))).toEqual({ rok: '2026', miesiac: '5' });
  });

  it('naliczenie odpisów wysyła rok i miesiąc liczbowo i pokazuje wynik', async () => {
    const http = konfiguruj(null);
    const fixture = TestBed.createComponent(SrodkiTrwale);
    fixture.detectChanges();
    http.expectOne('/api/v1/srodki-trwale/metadane').flush(META);
    http.expectOne('/api/v1/srodki-trwale/automat').flush({ wlaczony: false, zmienionoO: null });
    http
      .expectOne('/api/v1/srodki-trwale/metadane-listy')
      .flush({ columns: [], filters: [], sorts: [] });
    await tick();
    http.match((r) => r.url === '/api/v1/srodki-trwale').forEach((r) => r.flush([]));
    fixture.detectChanges();
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    przycisk(el, 'Nalicz i zaksięguj')!.click();
    await tick();
    const req = http.expectOne('/api/v1/srodki-trwale/odpisy');
    expect(typeof req.request.body.rok).toBe('number');
    expect(req.request.headers.has('Idempotency-Key')).toBe(true);
    req.flush({
      rok: 2026,
      miesiac: 5,
      suma: '90.00',
      wpisKpirId: 'w1',
      odpisy: [{ id: 's1', numerInwentarzowy: 'ST/1', nazwa: 'Laptop', kwota: '90.00' }],
      pominiete: [
        { id: 's2', numerInwentarzowy: 'ST/2', nazwa: 'Auto', kod: 'x', komunikat: 'Zaległy' },
      ],
    });
    await tick();
    http.match(() => true).forEach((r) => r.flush([]));
    fixture.detectChanges();
    expect(el.textContent).toContain('ST/1 Laptop: 90.00');
    expect(el.textContent).toContain('Zaległy');
  });

  it('automat: włączenie zapisuje ustawienie, a odmowa serwera cofa pole', async () => {
    const http = konfiguruj(null);
    const fixture = TestBed.createComponent(SrodkiTrwale);
    fixture.detectChanges();
    const url = '/api/v1/srodki-trwale/automat';
    http.expectOne(url).flush({ wlaczony: false, zmienionoO: null });
    await tick();
    fixture.detectChanges();
    const pole = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'mat-checkbox input',
    )!;
    expect(pole.checked).toBe(false);

    pole.click();
    fixture.detectChanges();
    const odmowa = http.expectOne(url);
    expect(odmowa.request.method).toBe('PUT');
    expect(odmowa.request.body).toEqual({ wlaczony: true });
    odmowa.flush({ title: 'Brak uprawnień' }, { status: 403, statusText: 'Forbidden' });
    await tick();
    fixture.detectChanges();
    expect(pole.checked).toBe(false);
    expect(fixture.nativeElement.querySelector('[role=alert]')).not.toBeNull();

    pole.click();
    http.expectOne(url).flush({ wlaczony: true, zmienionoO: '2026-06-15T10:00:00Z' });
    await tick();
    fixture.detectChanges();
    expect(pole.checked).toBe(true);
  });
});

describe('SrodekTrwalyKarta', () => {
  it('nowy środek: oświadczenia z reguł w payloadzie i przejście do karty', async () => {
    const http = konfiguruj(null);
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(SrodekTrwalyKarta);
    fixture.detectChanges();
    http.expectOne('/api/v1/srodki-trwale/metadane').flush(META);
    http.expectOne('/api/v1/srodki-trwale/metody').flush(METODY);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Pomoc de minimis');
    el.querySelector<HTMLInputElement>('mat-checkbox input')!.click();
    const nazwa = el.querySelector<HTMLInputElement>('mkp-dynamic-form input')!;
    nazwa.value = 'Laptop';
    nazwa.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    przycisk(el, 'Zapisz')!.click();
    await tick();
    const req = http.expectOne((r) => r.method === 'POST');
    expect(req.request.body).toMatchObject({
      nazwa: 'Laptop',
      oswiadczenia: ['pomoc_de_minimis'],
    });
    req.flush({ id: 's1' });
    await tick();
    expect(nawiguj).toHaveBeenCalledWith(['/srodki-trwale', 's1']);
  });

  it('karta: plan amortyzacji i operacja z _actions', async () => {
    const http = konfiguruj('s1');
    const fixture = TestBed.createComponent(SrodekTrwalyKarta);
    fixture.detectChanges();
    http.expectOne('/api/v1/srodki-trwale/metadane').flush(META);
    http.expectOne('/api/v1/srodki-trwale/metody').flush(METODY);
    await tick();
    http.expectOne('/api/v1/srodki-trwale/s1').flush({
      data: SRODEK,
      _actions: [
        {
          id: 'zwieksz-wartosc',
          label: 'Zwiększ wartość',
          method: 'POST',
          href: '/api/v1/srodki-trwale/s1/zwieksz-wartosc',
          enabled: true,
          disabledReason: null,
        },
      ],
    });
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('ST/1 · Laptop');
    expect(el.textContent).toContain('3510.00');
    expect(el.textContent).toContain('(zaksięgowano)');
    expect(przycisk(el, 'Zapisz')).toBeUndefined();
    przycisk(el, 'Zwiększ wartość')!.click();
    fixture.detectChanges();
    expect(el.querySelector('section.operacja h2')?.textContent).toContain('Zwiększ wartość');
  });
});

describe('SrodekTrwalyKarta — koszt po zbyciu', () => {
  const akcja = {
    id: 'koszt-zbycia',
    label: 'Ujmij wartość w kosztach',
    method: 'POST',
    href: '/api/v1/srodki-trwale/s1/koszt-zbycia',
    enabled: true,
    disabledReason: null,
    confirm: 'Dodać do księgi?',
  };

  async function otworz(srodek: object, zgoda = true) {
    const zapytaj = vi.fn().mockResolvedValue(zgoda);
    TestBed.overrideProvider(Potwierdzenie, { useValue: { zapytaj } });
    const http = konfiguruj('s1');
    const fixture = TestBed.createComponent(SrodekTrwalyKarta);
    fixture.detectChanges();
    http.expectOne('/api/v1/srodki-trwale/metadane').flush(META);
    http.expectOne('/api/v1/srodki-trwale/metody').flush(METODY);
    await tick();
    http.expectOne('/api/v1/srodki-trwale/s1').flush({ data: srodek, _actions: [akcja] });
    await tick();
    fixture.detectChanges();
    return { http, zapytaj, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('przycisk tylko po zbyciu; po zgodzie wysyła potwierdzenie warunków', async () => {
    const s = await otworz({ ...SRODEK, dataZbycia: '2026-12-15' });
    przycisk(s.el, akcja.label)!.click();
    await tick();
    expect(s.zapytaj).toHaveBeenCalledWith('Dodać do księgi?');
    const z = s.http.expectOne(akcja.href);
    expect(z.request.body).toEqual({ potwierdzamWarunki: true });
    z.flush({});
  });

  it('bez zgody nic nie wysyła', async () => {
    const s = await otworz({ ...SRODEK, dataZbycia: '2026-12-15' }, false);
    przycisk(s.el, akcja.label)!.click();
    await tick();
    s.http.expectNone(akcja.href);
  });

  it('niezbyty środek nie ma przycisku', async () => {
    const s = await otworz({ ...SRODEK, dataZbycia: null });
    expect(przycisk(s.el, akcja.label)).toBeUndefined();
  });

  it('pokazuje ujęty koszt z linkiem do zapisu', async () => {
    const s = await otworz({
      ...SRODEK,
      dataZbycia: '2026-12-15',
      kosztZbycia: '96666.67',
      wpisKpirZbyciaId: 'w1',
    });
    expect(s.el.querySelector('a[href="/kpir/zapis/w1"]')?.textContent).toContain('96666.67');
  });
});

describe('SrodekTrwalyKarta — JPK_ST', () => {
  const akcja = (id: string, label: string, method = 'POST') => ({
    id,
    label,
    method,
    href: `/api/v1/srodki-trwale/s1/${id}`,
    enabled: true,
    disabledReason: null,
  });

  it('przyczyna tylko przy likwidacji, a dane do JPK_ST wypełnione z karty i zapisywane PUT', async () => {
    const http = konfiguruj('s1');
    const fixture = TestBed.createComponent(SrodekTrwalyKarta);
    fixture.detectChanges();
    http.expectOne('/api/v1/srodki-trwale/metadane').flush(META);
    http.expectOne('/api/v1/srodki-trwale/metody').flush(METODY);
    await tick();
    http.expectOne('/api/v1/srodki-trwale/s1').flush({
      data: {
        ...SRODEK,
        sposobNabycia: 'FakturaVat',
        otwarcieDo: '2026-10-01',
        otwarcieUmorzenie: '33000.00',
      },
      _actions: [
        akcja('likwidacja', 'Likwidacja'),
        akcja('sprzedaz', 'Sprzedaż'),
        akcja('dane-ewidencji', 'Dane do JPK_ST', 'PUT'),
      ],
    });
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const pol = () => el.querySelectorAll('section.operacja input').length;
    const otwarcie = el.querySelector('[data-testid="st-otwarcie"]')?.textContent;
    expect(otwarcie).toMatch(/33000\.00\s+\(do 2026-10\)/);

    przycisk(el, 'Sprzedaż')!.click();
    fixture.detectChanges();
    const przySprzedazy = pol();
    przycisk(el, 'Likwidacja')!.click();
    fixture.detectChanges();
    expect(pol()).toBe(przySprzedazy + 1);

    przycisk(el, 'Dane do JPK_ST')!.click();
    fixture.detectChanges();
    await tick();
    fixture.detectChanges();
    const sekcja = el.querySelector('section.operacja') as HTMLElement;
    expect(sekcja.querySelector('input')!.value).toBe('FakturaVat');
    przycisk(sekcja, 'Zapisz')!.click();
    await tick();
    const z = http.expectOne('/api/v1/srodki-trwale/s1/dane-ewidencji');
    expect(z.request.method).toBe('PUT');
    expect(z.request.body.sposobNabycia).toBe('FakturaVat');
    z.flush(SRODEK);
  });
});

describe('SrodkiTrwaleJpk', () => {
  it('generuje roczny plik za poprzedni rok, pokazuje ostrzeżenia i link', async () => {
    const http = konfiguruj(null);
    const fixture = TestBed.createComponent(SrodkiTrwaleJpk);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/jpk/st/metadane-generowania')
      .flush({ pola: [pole('celZlozenia', 'text'), pole('rok', 'text')], uklad: null });
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    przycisk(el, 'Generuj')!.click();
    await tick();
    const z = http.expectOne('/api/v1/jpk/st');
    expect(z.request.headers.has('Idempotency-Key')).toBe(true);
    expect(z.request.body.rok).toBe(String(new Date().getFullYear() - 1));
    z.flush({ plik: { id: 'p1' }, ostrzezenia: ['Są nienaliczone odpisy'] });
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('a[href="/kpir/jpk/p1"]')).toBeTruthy();
    expect(el.textContent).toContain('Są nienaliczone odpisy');
  });
});

describe('PlanAmortyzacji', () => {
  it('pokazuje plan roku z sumami', async () => {
    const http = konfiguruj(null);
    const fixture = TestBed.createComponent(PlanAmortyzacji);
    fixture.detectChanges();
    const rok = new Date().getFullYear();
    http
      .expectOne((r) => r.url === '/api/v1/srodki-trwale/plan-amortyzacji')
      .flush({
        rok,
        pozycje: [
          {
            id: 's1',
            numerInwentarzowy: 'ST/1',
            nazwa: 'Laptop',
            miesiace: Array(12).fill('90.00'),
            suma: '1080.00',
          },
        ],
        razem: Array(12).fill('90.00'),
        suma: '1080.00',
      });
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('ST/1 Laptop');
    expect(el.textContent).toContain('1080.00');
  });
});
