import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MetadaneListy } from '../../core/ui-engine/models';
import { DynamicList } from './dynamic-list';

const kol = (name: string, order: number) => ({
  name,
  label: name,
  type: 'text' as const,
  order,
  sortable: true,
  sortKey: name,
  format: null,
});

const META: MetadaneListy = {
  columns: [kol('nazwa', 1), kol('email', 2)],
  filters: [],
  sorts: ['nazwa', 'email'],
  uklad: {
    id: 'u1',
    zrodlo: 'uzytkownik',
    wersja: 1,
    nazwa: 'Mój',
    uklad: {
      wersjaSchematu: 1,
      zakladki: [],
      sekcje: [],
      pola: [],
      kolumny: [
        {
          klucz: 'nazwa',
          widoczna: true,
          etykieta: null,
          kolejnosc: 1,
          szerokosc: 240,
          wyrownanie: 'right',
        },
        {
          klucz: 'email',
          widoczna: true,
          etykieta: null,
          kolejnosc: 2,
          szerokosc: null,
          wyrownanie: null,
        },
      ],
      sortowanie: { klucz: 'email', kierunek: 'desc' },
    },
  },
};

describe('DynamicList z układem (ADR-062)', () => {
  it('stosuje szerokość i wyrównanie kolumny oraz domyślne sortowanie z układu', async () => {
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
    const zapytanie = http.expectOne((r) => r.url === '/dane');
    expect(zapytanie.request.params.get('sort')).toContain('email');
    zapytanie.flush({ items: [{ id: '1', nazwa: 'A', email: 'a@x' }], nextCursor: null });
    await fixture.whenStable();
    fixture.detectChanges();
    const th = fixture.nativeElement.querySelector('th') as HTMLElement;
    const style =
      (th.getAttribute('style') ?? '') +
      (th.className ?? '') +
      Array.from(th.parentElement?.children ?? [])
        .map((c) => c.getAttribute('style') ?? '')
        .join('');
    expect(style).toContain('240');
    expect(style).toContain('right');
  });
});
