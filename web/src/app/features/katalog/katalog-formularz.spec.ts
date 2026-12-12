import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { KatalogFormularz } from './katalog-formularz';
import { KatalogLista } from './katalog-lista';

const POLE_KOD = {
  name: 'kod',
  type: 'text',
  label: 'Kod',
  order: 1,
  section: null,
  required: true,
  minLength: null,
  maxLength: 50,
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

const ID = '22222222-2222-2222-2222-222222222222';

describe('KatalogFormularz', () => {
  function utworz(id: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: { get: () => id } } },
        },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KatalogFormularz);
    fixture.detectChanges();
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('nowa pozycja: pobiera tylko metadane formularza (bez szczegółów) i pokazuje nagłówek', async () => {
    const { fixture, http, el } = utworz(null);
    http
      .expectOne((r) => r.url === '/api/v1/katalog/metadane-formularza')
      .flush({
        pola: [POLE_KOD],
      });
    await fixture.whenStable();
    fixture.detectChanges();
    http.verify();
    expect(el.querySelector('h1')?.textContent).toContain('Nowa pozycja katalogu');
    expect(el.textContent).toContain('Kod');
  });

  it('istniejąca pozycja: pobiera metadane z id, szczegóły i pokazuje akcje (archiwizuj) bez edycji', async () => {
    const { fixture, http, el } = utworz(ID);
    http
      .expectOne(
        (r) => r.url === '/api/v1/katalog/metadane-formularza' && r.params.get('id') === ID,
      )
      .flush({
        pola: [POLE_KOD],
      });
    await fixture.whenStable();
    http.expectOne(`/api/v1/katalog/${ID}`).flush({
      data: { id: ID, kod: 'SKU-1', zarchiwizowana: false },
      _actions: [
        {
          id: 'edytuj',
          label: 'Edytuj',
          method: 'PUT',
          href: `/api/v1/katalog/${ID}`,
          enabled: true,
          disabledReason: null,
        },
        {
          id: 'archiwizuj',
          label: 'Archiwizuj',
          method: 'POST',
          href: `/api/v1/katalog/${ID}/archiwizuj`,
          enabled: true,
          disabledReason: null,
        },
      ],
    });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).toContain('Archiwizuj');
    expect(el.textContent).not.toContain('Edytuj');
  });
});

describe('KatalogLista', () => {
  it('renderuje nagłówek, link do nowej pozycji i listę opartą o metadane', () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const fixture = TestBed.createComponent(KatalogLista);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('h1')?.textContent).toContain('Katalog');
    expect(el.querySelector('a')?.getAttribute('href')).toBe('/katalog/nowy');
    const http = TestBed.inject(HttpTestingController);
    http.expectOne('/api/v1/katalog/metadane-listy');
  });
});
