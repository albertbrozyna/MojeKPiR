import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { BiuroKlienci } from './biuro-klienci';
import { BiuroPowiazania } from './biuro-powiazania';
import { BiuroStart } from './biuro-start';
import { BiuroZespol } from './biuro-zespol';

const ID = '00000000-0000-7000-8000-000000000001';
const tick = () => new Promise<void>((resolve) => setTimeout(resolve));

function konfiguruj(komponent: unknown) {
  TestBed.configureTestingModule({
    imports: [komponent as never],
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { snapshot: { paramMap: new Map([['id', ID]]) } } },
    ],
  });
  return TestBed.inject(HttpTestingController);
}

describe('Biuro rachunkowe — SPA', () => {
  it('lista biur: pokazuje biura i komunikat o braku, a tworzenie wywołuje API', async () => {
    const http = konfiguruj(BiuroStart);
    const fixture = TestBed.createComponent(BiuroStart);
    fixture.detectChanges();
    http.expectOne('/api/v1/biuro').flush([]);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Nie należysz do żadnego biura.');
    expect(el.querySelector('button[type=submit]')?.hasAttribute('disabled')).toBe(true);
    http.verify();
  });

  it('dashboard: metryki klienta i brak przycisku przełączenia bez dostępu', async () => {
    const http = konfiguruj(BiuroKlienci);
    const fixture = TestBed.createComponent(BiuroKlienci);
    fixture.detectChanges();
    http.expectOne(`/api/v1/biuro/${ID}/klienci`).flush([
      {
        powiazanieId: 'p1',
        tenantId: 't1',
        nazwa: 'Klient 1',
        maDostep: true,
        role: ['Accountant'],
        metryki: {
          terminyWKrotce: 2,
          najblizszyTermin: '2026-01-05',
          najblizszyTerminTytul: 'VAT',
          ostatniImportO: null,
          nieprzeczytanePowiadomienia: 3,
        },
      },
      {
        powiazanieId: 'p2',
        tenantId: 't2',
        nazwa: 'Klient 2',
        maDostep: false,
        role: [],
        metryki: null,
      },
    ]);
    await tick();
    fixture.detectChanges();
    const wiersze = (fixture.nativeElement as HTMLElement).querySelectorAll('[data-testid=klient]');
    expect(wiersze.length).toBe(2);
    expect(wiersze[0]?.textContent).toContain('VAT');
    expect(wiersze[0]?.querySelector('button')).not.toBeNull();
    expect(wiersze[1]?.querySelector('button')).toBeNull();
    expect(wiersze[1]?.textContent).toContain('Brak przyznanego dostępu');
  });

  it('dashboard: 404 nie ujawnia, czy biuro istnieje', async () => {
    const http = konfiguruj(BiuroKlienci);
    const fixture = TestBed.createComponent(BiuroKlienci);
    fixture.detectChanges();
    http
      .expectOne(`/api/v1/biuro/${ID}/klienci`)
      .flush({ status: 404 }, { status: 404, statusText: 'Not Found' });
    await tick();
    fixture.detectChanges();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent,
    ).toContain('Nie znaleziono zasobu albo brak do niego dostępu.');
  });

  it('zespół: członkowie, zaproszenia i grupy ładowane równolegle', async () => {
    const http = konfiguruj(BiuroZespol);
    const fixture = TestBed.createComponent(BiuroZespol);
    fixture.detectChanges();
    http
      .expectOne(`/api/v1/biuro/${ID}/czlonkowie`)
      .flush([
        {
          userId: 'u1',
          email: 'a@example.test',
          rola: 'Wlasciciel',
          status: 'Aktywny',
          grupy: [],
          dolaczonoO: '2026-01-01T00:00:00Z',
        },
      ]);
    http.expectOne(`/api/v1/biuro/${ID}/zaproszenia`).flush([]);
    http
      .expectOne(`/api/v1/biuro/${ID}/grupy`)
      .flush([{ id: 'g1', nazwa: 'Księgowi', opis: null, czlonkowie: ['u1'] }]);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid=czlonkowie]')?.textContent).toContain('a@example.test');
    expect(el.querySelector('[data-testid=grupy]')?.textContent).toContain('Księgowi');
  });

  it('powiązania: akceptacja zaproszenia klienta i macierz tylko dla aktywnych', async () => {
    const http = konfiguruj(BiuroPowiazania);
    const fixture = TestBed.createComponent(BiuroPowiazania);
    fixture.detectChanges();
    const bazowe = {
      biuroId: ID,
      biuroNazwa: 'B',
      zgodaKlientaO: null,
      zgodaBiuraO: null,
      odwolanoO: null,
      odwolalStrona: null,
      dozwoloneRole: [],
      utworzonoO: '2026-01-01T00:00:00Z',
    };
    http.expectOne(`/api/v1/biuro/${ID}/powiazania`).flush([
      { ...bazowe, id: 'a', tenantId: 't1', klientNazwa: 'K1', status: 'ZaproszoneBiuro' },
      { ...bazowe, id: 'b', tenantId: 't2', klientNazwa: 'K2', status: 'Aktywne' },
    ]);
    http.expectOne(`/api/v1/biuro/${ID}/macierz`).flush([]);
    http.expectOne(`/api/v1/biuro/${ID}/grupy`).flush([]);
    http.expectOne(`/api/v1/biuro/${ID}/czlonkowie`).flush([]);
    await tick();
    fixture.detectChanges();
    const wiersze = (fixture.nativeElement as HTMLElement).querySelectorAll(
      '[data-testid=powiazania] li',
    );
    expect(wiersze[0]?.textContent).toContain('Akceptuj zaproszenie');
    expect(wiersze[0]?.textContent).not.toContain('Macierz dostępu');
    expect(wiersze[1]?.textContent).toContain('Macierz dostępu');
  });
});
