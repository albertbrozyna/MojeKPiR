import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MetadaneListy } from '../../core/ui-engine/models';
import { DynamicList } from './dynamic-list';

const META: MetadaneListy = {
  columns: [
    {
      name: 'nazwa',
      label: 'Nazwa',
      type: 'text',
      order: 1,
      sortable: true,
      sortKey: 'nazwa',
      format: null,
    },
    {
      name: 'dostawca',
      label: 'Dostawca',
      type: 'boolean',
      order: 2,
      sortable: false,
      sortKey: null,
      format: null,
    },
  ],
  filters: [{ name: 'q', label: 'Szukaj', type: 'text', options: null }],
  sorts: ['nazwa'],
};

describe('DynamicList', () => {
  async function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DynamicList);
    fixture.componentRef.setInput('metadaneUrl', '/meta');
    fixture.componentRef.setInput('daneUrl', '/dane');
    fixture.componentRef.setInput('linkWiersza', '/kontrahenci');
    fixture.detectChanges();
    http.expectOne('/meta').flush(META);
    await fixture.whenStable();
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('ładuje metadane i dane, renderuje kolumny, link w pierwszej kolumnie i dociąga kolejną stronę', async () => {
    const { fixture, http, el } = await utworz();
    http
      .expectOne((r) => r.url === '/dane' && !r.params.has('cursor'))
      .flush({ items: [{ id: '1', nazwa: 'ACME', dostawca: true }], nextCursor: 'c1' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('th')?.textContent).toContain('Nazwa');
    expect(el.querySelector('td a')?.getAttribute('href')).toBe('/kontrahenci/1');
    expect(el.textContent).toContain('Tak');

    const wiecej = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Więcej'),
    );
    wiecej?.click();
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('cursor') === 'c1')
      .flush({ items: [{ id: '2', nazwa: 'Beta', dostawca: false }], nextCursor: null });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('tbody tr')).toHaveLength(2);
    http.verify();
  });

  it('przyjmuje odpowiedź bez paginacji (zwykła tablica) jako jedyną stronę', async () => {
    const { fixture, http, el } = await utworz();
    http.expectOne('/dane').flush([
      { id: '1', nazwa: 'A', dostawca: false },
      { id: '2', nazwa: 'B', dostawca: true },
    ]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('tbody tr')).toHaveLength(2);
    expect(
      Array.from(el.querySelectorAll('button')).some((b) => b.textContent?.includes('Więcej')),
    ).toBe(false);
    http.verify();
  });

  it('sortowanie po kluczu z metadanych i filtr jako parametry zapytania', async () => {
    const { fixture, http, el } = await utworz();
    http.expectOne('/dane').flush({ items: [], nextCursor: null });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).toContain('Brak wyników.');

    (el.querySelector('th button') as HTMLButtonElement).click();
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('sort') === 'nazwa')
      .flush({ items: [], nextCursor: null });
    await fixture.whenStable();
    (el.querySelector('th button') as HTMLButtonElement).click();
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('sort') === '-nazwa')
      .flush({ items: [], nextCursor: null });
    http.verify();
  });

  it('wartości domyślne filtrów trafiają do zapytania, status (enum) ma etykietę z opcji filtra, a kwota jest sformatowana', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DynamicList);
    fixture.componentRef.setInput('metadaneUrl', '/meta');
    fixture.componentRef.setInput('daneUrl', '/dane');
    fixture.componentRef.setInput('linkWiersza', '/kpir/zapis');
    fixture.componentRef.setInput('domyslneFiltry', { rok: '2026' });
    fixture.detectChanges();
    http.expectOne('/meta').flush({
      columns: [
        {
          name: 'lp',
          label: 'Lp',
          type: 'decimal',
          order: 1,
          sortable: false,
          sortKey: null,
          format: null,
        },
        {
          name: 'status',
          label: 'Status',
          type: 'enum',
          order: 2,
          sortable: false,
          sortKey: null,
          format: null,
        },
        {
          name: 'kwoty.x',
          label: 'Kwota',
          type: 'money',
          order: 3,
          sortable: false,
          sortKey: null,
          format: null,
        },
      ],
      filters: [
        { name: 'rok', label: 'Rok', type: 'decimal', options: null },
        {
          name: 'status',
          label: 'Status',
          type: 'enum',
          options: [{ value: 'Roboczy', label: 'Bufor' }],
        },
      ],
      sorts: [],
    });
    await fixture.whenStable();
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('rok') === '2026')
      .flush({
        items: [{ id: 'z1', lp: null, status: 'Roboczy', kwoty: { x: '1234.5' } }],
        nextCursor: null,
      });
    await fixture.whenStable();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Bufor');
    expect(el.textContent).toContain('1\u00a0234,50');
    // Pusta pierwsza kolumna (Lp bufora) nadal jest odnośnikiem do zapisu.
    expect(el.querySelector('td a')?.textContent).toContain('—');
    expect(el.querySelector('td a')?.getAttribute('href')).toBe('/kpir/zapis/z1');
    http.verify();
  });
});
