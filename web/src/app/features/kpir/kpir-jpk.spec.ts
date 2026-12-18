import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirJpk, wartosciGenerowania, zlecenieZPayloadu } from './kpir-jpk';
import { KpirJpkPlik, etykietaCelu, etykietaStatusuJpk } from './kpir-jpk-plik';

const tick = () => new Promise<void>((r) => setTimeout(r));

const plik = (id: string, status: string) => ({
  id,
  rodzaj: 'JPK_PKPIR',
  kodSystemowy: 'JPK_PKPIR (3)',
  celZlozenia: 1,
  dataOd: '2026-01-01',
  dataDo: '2026-12-31',
  rok: 2026,
  status,
  sha256: 'x',
  rozmiarBajtow: 10,
  liczbaWierszy: 3,
  sumaPrzychodow: '100.00',
  ostrzezenia: ['Uzupełniono pole „Nie dotyczy”'],
  wygenerowanoO: '2027-01-02T00:00:00Z',
  zatwierdzonoO: null,
  wyslanoO: null,
  dataWyslania: null,
  numerReferencyjny: null,
  zastapionoO: null,
});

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

const przycisk = (el: HTMLElement, tekst: string) =>
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === tekst);

describe('JPK_PKPIR — logika formularza', () => {
  it('na żądanie z zakresem dat: rok pomijany; roczny bez zmian', () => {
    expect(
      zlecenieZPayloadu({ celZlozenia: '0', rok: 2026, dataOd: '2026-01-01', dataDo: null }),
    ).toMatchObject({ rok: null, dataOd: '2026-01-01' });
    expect(zlecenieZPayloadu({ celZlozenia: '1', rok: 2026 })).toEqual({
      celZlozenia: '1',
      rok: 2026,
    });
  });

  it('wartości początkowe: złożenie za poprzedni rok', () => {
    expect(wartosciGenerowania(new Date(2027, 0, 5))).toMatchObject({
      celZlozenia: '1',
      rok: '2026',
    });
  });

  it('etykiety statusów i celu', () => {
    expect(etykietaStatusuJpk('Wyslany')).toBe('Wysłany');
    expect(etykietaCelu(0)).toBe('Na żądanie');
  });
});

describe('KpirJpk (ekran z metadanych)', () => {
  it('generuje plik z formularza metadanych i odświeża listę plików', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirJpk);
    const el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    const listaMeta = {
      columns: [
        {
          name: 'dataOd',
          label: 'Od',
          type: 'date',
          order: 1,
          sortable: false,
          sortKey: null,
          format: null,
        },
      ],
      filters: [],
      sorts: [],
    };
    http.expectOne('/api/v1/kpir/jpk/metadane-listy').flush(listaMeta);
    http.expectOne('/api/v1/kpir/jpk/metadane-generowania').flush({
      pola: [
        pole('celZlozenia', 'enum', {
          required: true,
          options: [
            { value: '1', label: 'Złożenie' },
            { value: '0', label: 'Na żądanie' },
          ],
        }),
        pole('rok', 'decimal'),
        pole('podatnik.imiePierwsze', 'text'),
      ],
      uklad: null,
      danePodatnikaZProfilu: false,
    });
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/jpk').flush([plik('a', 'Wygenerowany')]);
    await tick();
    fixture.detectChanges();
    expect(el.querySelectorAll('mkp-dostosuj-widok')).toHaveLength(2);
    expect(el.textContent).toContain('Uzupełnij dane podatnika w profilu firmy');
    expect(el.querySelector('td a')?.getAttribute('href')).toBe('/kpir/jpk/a');

    const imie = el.querySelectorAll<HTMLInputElement>('mkp-dynamic-form input')[1]!;
    imie.value = 'Jan';
    imie.dispatchEvent(new Event('input'));
    przycisk(el, 'Generuj')!.click();
    await tick();
    const req = http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/kpir/jpk/pkpir');
    expect(req.request.body).toMatchObject({
      celZlozenia: '1',
      rok: new Date().getFullYear() - 1,
      podatnik: { imiePierwsze: 'Jan' },
    });
    req.flush({ plik: plik('b', 'Wygenerowany'), ostrzezenia: ['Brak spisu'] });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Brak spisu');
    expect(el.textContent).toContain('Otwórz plik');
    http.expectOne('/api/v1/kpir/jpk/metadane-listy').flush(listaMeta);
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/jpk').flush([]);
    http.verify();
  });
});

describe('KpirJpk (dane podatnika z profilu)', () => {
  it('bez pól podatnika pokazuje informację o danych z profilu i ewidencji', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirJpk);
    const el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    http
      .expectOne('/api/v1/kpir/jpk/metadane-listy')
      .flush({ columns: [], filters: [], sorts: [] });
    http.expectOne('/api/v1/kpir/jpk/metadane-generowania').flush({
      pola: [pole('rok', 'decimal')],
      uklad: null,
      danePodatnikaZProfilu: true,
    });
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/jpk').flush([]);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('pochodzą z profilu firmy');
    expect(el.textContent).not.toContain('Uzupełnij dane podatnika');
    http.verify();
  });
});

describe('KpirJpkPlik (operacje z _actions)', () => {
  const akcja = (id: string, label: string, method = 'POST') => ({
    id,
    label,
    method,
    href: `/api/v1/kpir/jpk/a/${id}`,
    enabled: true,
    disabledReason: null,
  });

  async function start(status: string, akcje: unknown[]) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ id: 'a' }) } },
        },
      ],
    });
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirJpkPlik);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/jpk/a/akcje').flush({ data: plik('a', status), _actions: akcje });
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('przyciski z _actions: zatwierdzenie odświeża akcje, ostrzeżenia widoczne', async () => {
    const { http, fixture, el } = await start('Wygenerowany', [
      akcja('pobierz', 'Pobierz', 'GET'),
      akcja('waliduj', 'Waliduj', 'GET'),
      akcja('zatwierdz', 'Zatwierdź'),
    ]);
    expect(el.textContent).toContain('Nie dotyczy');
    expect(przycisk(el, 'Oznacz jako wysłany')).toBeUndefined();

    przycisk(el, 'Zatwierdź')!.click();
    await tick();
    http.expectOne('/api/v1/kpir/jpk/a/zatwierdz').flush(plik('a', 'Zatwierdzony'));
    await tick();
    http.expectOne('/api/v1/kpir/jpk/a/akcje').flush({
      data: plik('a', 'Zatwierdzony'),
      _actions: [
        akcja('pobierz', 'Pobierz', 'GET'),
        akcja('oznacz-wyslany', 'Oznacz jako wysłany'),
      ],
    });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Plik zatwierdzony.');
    expect(przycisk(el, 'Zatwierdź')).toBeUndefined();

    przycisk(el, 'Oznacz jako wysłany')!.click();
    fixture.detectChanges();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await tick();
    const req = http.expectOne('/api/v1/kpir/jpk/a/oznacz-wyslany');
    expect(req.request.body.dataWyslania).toBeTruthy();
    expect(req.request.body.numerReferencyjny).toBeNull();
  });

  it('walidacja XSD pokazuje błędy schematu', async () => {
    const { http, fixture, el } = await start('Wygenerowany', [akcja('waliduj', 'Waliduj', 'GET')]);
    przycisk(el, 'Waliduj')!.click();
    await tick();
    http.expectOne('/api/v1/kpir/jpk/a/walidacja').flush({
      id: 'a',
      poprawny: false,
      skrotZgodny: true,
      bledy: [{ linia: 3, pozycja: 7, wiersz: null, komunikat: 'Brak elementu K_1' }],
    });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('3:7');
    expect(el.textContent).toContain('Brak elementu K_1');
  });
});
