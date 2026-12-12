import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Akcje } from './akcje';

const KATALOG = [
  {
    kod: 'kontrahent',
    nazwa: 'Kontrahent',
    akcje: [
      {
        kod: 'edytuj',
        etykieta: 'Edytuj',
        wymaganeUprawnienie: 'kontrahenci.edycja',
        zrodlo: 'wbudowana',
      },
      {
        kod: 'archiwizuj',
        etykieta: 'Archiwizuj',
        wymaganeUprawnienie: 'kontrahenci.edycja',
        zrodlo: 'wbudowana',
      },
    ],
  },
];

describe('Akcje (edytor dostosowań)', () => {
  async function start() {
    TestBed.configureTestingModule({
      imports: [Akcje],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Akcje);
    fixture.detectChanges();
    http.expectOne('/api/v1/akcje/katalog').flush(KATALOG);
    await fixture.whenStable();
    http
      .expectOne(
        (r) => r.url === '/api/v1/akcje/dostosowania' && r.params.get('typZasobu') === 'kontrahent',
      )
      .flush([]);
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('wyświetla akcje z katalogu serwera', async () => {
    const { el, http } = await start();
    expect(el.textContent).toContain('Edytuj');
    expect(el.textContent).toContain('archiwizuj');
    http.verify();
  });

  it('zapisuje nowe dostosowanie (puste pola jako null) w wybranym zakresie', async () => {
    const { el, http, fixture } = await start();
    const przyciski = Array.from(el.querySelectorAll('mat-card-content ul button'));
    (przyciski[1] as HTMLButtonElement).click();
    fixture.detectChanges();
    const input = el.querySelector('input[formcontrolname="etykieta"]') as HTMLInputElement;
    input.value = 'Do archiwum';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    const req = http.expectOne('/api/v1/akcje/dostosowania');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      zakres: 'ja',
      typZasobu: 'kontrahent',
      kodAkcji: 'archiwizuj',
      dane: {
        ukryta: false,
        etykieta: 'Do archiwum',
        kolejnosc: null,
        grupa: null,
        ikona: null,
        potwierdzenie: null,
        skrot: null,
        styl: null,
      },
    });
    req.flush({});
    await fixture.whenStable();
    http.expectOne((r) => r.params.get('typZasobu') === 'kontrahent').flush([]);
  });

  it('pokazuje komunikat o braku uprawnień przy 403', async () => {
    const { el, http, fixture } = await start();
    (el.querySelectorAll('mat-card-content ul button')[0] as HTMLButtonElement).click();
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/akcje/dostosowania')
      .flush({ title: 'Forbidden' }, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Brak uprawnień');
  });
});
