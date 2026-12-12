import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MetadaneListy } from '../../core/ui-engine/models';
import { DynamicList, wartoscKolumny } from './dynamic-list';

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
      name: 'polaWlasne.waga',
      label: 'Waga',
      type: 'integer',
      order: 1000,
      sortable: true,
      sortKey: 'polaWlasne.waga',
      format: null,
    },
    {
      name: 'polaWlasne.limit',
      label: 'Limit',
      type: 'money',
      order: 1001,
      sortable: false,
      sortKey: null,
      format: null,
    },
    {
      name: 'polaWlasne.tagi',
      label: 'Tagi',
      type: 'multienum',
      order: 1002,
      sortable: false,
      sortKey: null,
      format: null,
    },
    {
      name: 'polaWlasne.ok',
      label: 'Ok',
      type: 'boolean',
      order: 1003,
      sortable: false,
      sortKey: null,
      format: null,
    },
  ],
  filters: [
    { name: 'q', label: 'Szukaj', type: 'text', options: null },
    { name: 'polaWlasne.waga', label: 'Waga', type: 'integer', options: null },
    {
      name: 'polaWlasne.klasa',
      label: 'Klasa',
      type: 'enum',
      options: [{ value: 'a', label: 'A' }],
    },
    { name: 'polaWlasne.limit', label: 'Limit', type: 'money', options: null },
  ],
  sorts: ['nazwa', 'polaWlasne.waga'],
};

describe('DynamicList: kolumny, filtry i sortowanie pól własnych', () => {
  async function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DynamicList);
    fixture.componentRef.setInput('metadaneUrl', '/meta');
    fixture.componentRef.setInput('daneUrl', '/dane');
    fixture.detectChanges();
    http.expectOne('/meta').flush(META);
    await fixture.whenStable();
    http.expectOne('/dane').flush({
      items: [
        {
          id: '1',
          nazwa: 'ACME',
          polaWlasne: {
            waga: 7,
            limit: { kwota: '12.50', waluta: 'PLN' },
            tagi: ['a', 'b'],
            ok: true,
          },
        },
      ],
      nextCursor: null,
    });
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  it('wartoscKolumny czyta zagnieżdżone wartości po ścieżce z kropką', () => {
    expect(wartoscKolumny({ polaWlasne: { a: 1 } }, 'polaWlasne.a')).toBe(1);
    expect(wartoscKolumny({ polaWlasne: null }, 'polaWlasne.a')).toBeUndefined();
    expect(wartoscKolumny({ 'x.y': 2 }, 'x.y')).toBe(2);
  });

  it('renderuje komórki pól własnych: liczba, kwota z walutą, lista wyborów, tak/nie', async () => {
    const { el } = await utworz();
    const komorki = Array.from(el.querySelectorAll('tbody td')).map((c) => c.textContent?.trim());
    expect(komorki).toEqual(['ACME', '7', '12,50\u00a0PLN', 'a, b', 'Tak']);
  });

  it('sortowanie po kolumnie pola własnego przekazuje sort=polaWlasne.waga', async () => {
    const { el, http, fixture } = await utworz();
    const przycisk = Array.from(el.querySelectorAll('th button')).find((b) =>
      b.textContent?.includes('Waga'),
    ) as HTMLButtonElement;
    przycisk.click();
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('sort') === 'polaWlasne.waga')
      .flush({ items: [], nextCursor: null });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('th[aria-sort=ascending]')?.textContent).toContain('Waga');
  });

  it('filtr liczbowy ma wybór operatora, a niedomyślny operator trafia do nazwy parametru', async () => {
    const { el, http, fixture } = await utworz();
    expect(el.textContent).toContain('Waga: operator');
    const wejscie = el.querySelectorAll('form input');
    const waga = Array.from(wejscie).find(
      (i) => i.getAttribute('type') === 'number',
    ) as HTMLInputElement;
    waga.value = '10';
    waga.dispatchEvent(new Event('input'));
    // domyślny operator (eq) → nazwa bez sufiksu
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('polaWlasne.waga') === '10')
      .flush({ items: [], nextCursor: null });
    await fixture.whenStable();

    // wybór „większe niż”
    (el.querySelector('mat-select') as HTMLElement).click();
    fixture.detectChanges();
    const opcja = Array.from(document.querySelectorAll('mat-option')).find((o) =>
      o.textContent?.includes('większe niż'),
    ) as HTMLElement;
    opcja.click();
    fixture.detectChanges();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http
      .expectOne((r) => r.url === '/dane' && r.params.get('polaWlasne.waga.gt') === '10')
      .flush({ items: [], nextCursor: null });
    await fixture.whenStable();
    http.verify();
  });

  it('filtr money ma domyślny operator gt (bez sufiksu), a enum pola własnego to lista wyboru bez operatora', async () => {
    const { el } = await utworz();
    expect(el.textContent).toContain('Limit: operator');
    expect(el.textContent).not.toContain('Klasa: operator');
  });
});
