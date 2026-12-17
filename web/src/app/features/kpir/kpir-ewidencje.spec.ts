import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirEwidencja } from './kpir-ewidencja';
import { KpirEwidencje } from './kpir-ewidencje';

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
  naDzien: '2026-02-28',
  pola: [
    pole('rodzaj', 'enum', {
      required: true,
      options: [{ value: 'ZestawienieSprzedazy', label: 'Zestawienie sprzedaży' }],
    }),
    pole('rok', 'decimal', { required: true }),
    pole('miesiac', 'decimal', { required: true }),
    pole('uwagi', 'textarea'),
  ],
  uklad: null,
  polaPozycji: [
    pole('data', 'date', { required: true }),
    pole('kwota', 'money', { required: true }),
  ],
  ukladPozycji: null,
};

const EWIDENCJA = {
  id: 'e1',
  rodzaj: 'ZestawienieSprzedazy',
  rok: 2026,
  miesiac: 2,
  status: 'Otwarta',
  pozycje: [{ lp: 1, rodzaj: 's', data: '2026-02-03', kwota: '100.00', kwotaWKsiedze: '100.00' }],
  suma: '100.00',
  uwagi: null,
  wpisyKpir: [],
};

const akcja = (id: string, label: string, enabled = true) => ({
  id,
  label,
  method: 'POST',
  href: `/api/v1/kpir/ewidencje/e1/${id}`,
  enabled,
  disabledReason: enabled ? null : 'Powód',
});

function utworz(id: string | null) {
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
  const http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(KpirEwidencja);
  return { http, fixture, el: fixture.nativeElement as HTMLElement };
}

const przycisk = (el: HTMLElement, tekst: string) =>
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === tekst);

describe('KpirEwidencje (lista)', () => {
  it('lista z metadanych z filtrem roku i edytorem układu', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirEwidencje);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/ewidencje/metadane-listy').flush({
      columns: [
        { name: 'okres', label: 'Miesiąc', type: 'text', order: 1, sortable: false },
        { name: 'suma', label: 'Suma do księgi', type: 'money', order: 2, sortable: false },
      ],
      filters: [{ name: 'rok', label: 'Rok', type: 'decimal', options: null }],
      sorts: [],
    });
    await tick();
    const req = http.expectOne((r) => r.url === '/api/v1/kpir/ewidencje');
    expect(req.request.params.get('rok')).toBe(String(new Date().getFullYear()));
    req.flush([{ id: 'e1', okres: '2026-02', suma: '100.00' }]);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Dostosuj widok');
    expect(el.textContent).toContain('Suma do księgi');
    expect(el.querySelector('td a')?.getAttribute('href')).toBe('/kpir/ewidencje/e1');
  });
});

describe('KpirEwidencja (formularz z metadanych)', () => {
  it('nowa ewidencja: domyślny rodzaj i okres, zapis z pozycją i przejście do ewidencji', async () => {
    const { http, fixture, el } = utworz(null);
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.detectChanges();
    http.expectOne((r) => r.url === '/api/v1/kpir/ewidencje/metadane-formularza').flush(META);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Dostosuj widok');
    przycisk(el, 'Dodaj pozycję')!.click();
    fixture.detectChanges();
    const pola = el.querySelectorAll<HTMLInputElement>('section.pozycja input');
    pola[0]!.value = '2026-02-03';
    pola[0]!.dispatchEvent(new Event('input'));
    pola[1]!.value = '100';
    pola[1]!.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    przycisk(el, 'Zapisz')!.click();
    await tick();
    const req = http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/kpir/ewidencje');
    expect(req.request.body).toMatchObject({
      rodzaj: 'ZestawienieSprzedazy',
      miesiac: new Date().getMonth() + 1,
    });
    expect(req.request.body.pozycje).toHaveLength(1);
    req.flush({ ...EWIDENCJA, id: 'n1' });
    await tick();
    expect(nawiguj).toHaveBeenCalledWith(['/kpir/ewidencje', 'n1']);
  });

  it('istniejąca ewidencja: metadane na koniec miesiąca, wpis do księgi z _actions', async () => {
    const { http, fixture, el } = utworz('e1');
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/ewidencje/e1/akcje').flush({
      data: EWIDENCJA,
      _actions: [akcja('edytuj', 'Edytuj'), akcja('wpisz-do-ksiegi', 'Wpisz do księgi')],
    });
    await tick();
    http
      .expectOne(
        (r) => r.url.endsWith('/metadane-formularza') && r.params.get('naDzien') === '2026-02-28',
      )
      .flush(META);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('100.00');
    przycisk(el, 'Wpisz do księgi')!.click();
    await tick();
    http
      .expectOne((r) => r.method === 'POST' && r.url.endsWith('/e1/wpisz-do-ksiegi'))
      .flush({ ...EWIDENCJA, status: 'Wpisana', wpisyKpir: ['w1'] });
    await tick();
    http.expectOne('/api/v1/kpir/ewidencje/e1/akcje').flush({
      data: { ...EWIDENCJA, status: 'Wpisana', wpisyKpir: ['w1'] },
      _actions: [akcja('edytuj', 'Edytuj', false)],
    });
    await tick();
    http.expectOne((r) => r.url.endsWith('/metadane-formularza')).flush(META);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Ewidencja wpisana do bufora księgi.');
    expect(przycisk(el, 'Zapisz')).toBeUndefined();
  });
});
