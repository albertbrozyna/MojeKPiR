import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { PismoEkran } from './pismo';
import { PismoNowe } from './pismo-nowe';
import { Pismo } from './rozrachunki-modele';

const URL_API = '/api/v1/windykacja/pisma';
const PISMO: Pismo = {
  id: 'n1',
  rodzaj: 'nota_odsetkowa',
  numer: 'NO/1/2026',
  dluznik: { id: 'k1', nazwa: 'Dłużnik SA', nip: '1234563218' },
  dataWystawienia: '2026-12-20',
  terminZaplaty: '2026-12-27',
  waluta: 'PLN',
  tresc: 'Obciążamy odsetkami.',
  zaleglosc: '1000.00',
  odsetki: '69.84',
  rekompensata: '170.00',
  razem: '239.84',
  anulowane: false,
  powodAnulowania: null,
  pozycje: [
    {
      rozrachunekId: 'r1',
      numer: 'FV/7',
      termin: '2026-06-26',
      saldo: '1000.00',
      odsetki: '69.84',
      okresy: [
        {
          od: '2026-06-27',
          do: '2026-06-30',
          dni: 4,
          zaleglosc: '1230.00',
          procent: '14',
          odsetki: '1.89',
        },
      ],
      rekompensata: { euro: '40', kurs: '4.25', tabelaNbp: '103/A/NBP/2026', kwota: '170.00' },
    },
  ],
};
const AKCJE = [
  { id: 'pdf', label: 'Pobierz PDF', method: 'GET', href: `${URL_API}/n1/pdf`, enabled: true },
  {
    id: 'anuluj',
    label: 'Anuluj pismo',
    method: 'POST',
    href: `${URL_API}/n1/anuluj`,
    enabled: true,
  },
];

function utworz<T>(typ: Type<T>, params: Record<string, string>, query: Record<string, string>) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      {
        provide: ActivatedRoute,
        useValue: {
          paramMap: of(convertToParamMap(params)),
          snapshot: { queryParamMap: convertToParamMap(query) },
        },
      },
    ],
  });
  const f: ComponentFixture<T> = TestBed.createComponent(typ);
  f.detectChanges();
  return { f, http: TestBed.inject(HttpTestingController), el: f.nativeElement as HTMLElement };
}

function przycisk(el: HTMLElement, tekst: string): HTMLButtonElement {
  return [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === tekst)!;
}

/** Czeka, aż ekran skończy poprzednią operację i odblokuje przycisk. */
async function kliknij(f: ComponentFixture<unknown>, tekst: string): Promise<void> {
  await vi.waitFor(() => {
    f.detectChanges();
    expect(przycisk(f.nativeElement, tekst)?.disabled).toBe(false);
  });
  przycisk(f.nativeElement, tekst).click();
}

describe('windykacja', () => {
  it('pokazuje wyliczenie, pobiera PDF i anuluje z powodem', async () => {
    const { f, http, el } = utworz(PismoEkran, { id: 'n1' }, {});
    http.expectOne(`${URL_API}/n1`).flush({ data: PISMO, _actions: AKCJE });
    await f.whenStable();
    f.detectChanges();
    expect(el.textContent).toContain('NO/1/2026');
    expect(el.textContent).toContain('2026-06-27 – 2026-06-30');
    expect(el.textContent).toContain('103/A/NBP/2026');

    const zapis = vi
      .spyOn(
        f.componentInstance as unknown as { zapiszPlik(b: Blob, n: string): void },
        'zapiszPlik',
      )
      .mockImplementation(() => undefined);
    await kliknij(f, 'Pobierz PDF');
    http.expectOne(`${URL_API}/n1/pdf`).flush(new Blob(['x']));
    await vi.waitFor(() => expect(zapis).toHaveBeenCalledWith(expect.anything(), 'NO-1-2026.pdf'));

    f.detectChanges();
    const powod = el.querySelector<HTMLInputElement>('input[name=powod]')!;
    powod.value = 'pomyłka';
    powod.dispatchEvent(new Event('input'));
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const anulowanie = http.expectOne(`${URL_API}/n1/anuluj`);
    expect(anulowanie.request.body).toEqual({ powod: 'pomyłka' });
    anulowanie.flush({});
    (await vi.waitFor(() => http.expectOne(`${URL_API}/n1`))).flush({
      data: { ...PISMO, anulowane: true, powodAnulowania: 'pomyłka' },
      _actions: [],
    });
    await f.whenStable();
    f.detectChanges();
    await vi.waitFor(() => {
      f.detectChanges();
      expect(el.textContent).toContain('Pismo anulowane. Powód: pomyłka');
    });
    http.verify();
  });

  it('wybiera wskazaną należność, przelicza i wystawia; po błędzie zmienia klucz', async () => {
    const { f, http, el } = utworz(PismoNowe, {}, { rozrachunek: 'r1' });
    http.expectOne(`${URL_API}/metadane-formularza`).flush({ pola: [], uklad: null });
    (await vi.waitFor(() => http.expectOne((r) => r.url === '/api/v1/rozrachunki'))).flush({
      items: [],
      nextCursor: null,
    });
    // Zapłacona po terminie nie jest na liście zaległości, więc ekran dociąga ją osobno.
    (await vi.waitFor(() => http.expectOne('/api/v1/rozrachunki/r1'))).flush({
      data: {
        id: 'r1',
        numer: 'FV/7',
        kontrahent: { nazwa: 'Dłużnik SA' },
        termin: '2026-06-26',
        saldo: '0.00',
        waluta: 'PLN',
      },
      _actions: [],
    });
    await f.whenStable();
    f.detectChanges();

    await kliknij(f, 'Przelicz');
    const podglad = http.expectOne(`${URL_API}/podglad`);
    expect(podglad.request.body.rozrachunki).toEqual(['r1']);
    podglad.flush(PISMO);
    await f.whenStable();
    f.detectChanges();
    await vi.waitFor(() => {
      f.detectChanges();
      expect(el.textContent).toContain('Do zapłaty:');
    });

    await kliknij(f, 'Wystaw');
    const pierwsze = http.expectOne(URL_API);
    pierwsze.flush(
      { title: 'Brak serii', status: 422 },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await f.whenStable();
    f.detectChanges();
    await vi.waitFor(() => {
      f.detectChanges();
      expect(el.querySelector('[role=alert]')).not.toBeNull();
    });

    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await kliknij(f, 'Wystaw');
    const drugie = http.expectOne(URL_API);
    expect(drugie.request.headers.get('Idempotency-Key')).not.toBe(
      pierwsze.request.headers.get('Idempotency-Key'),
    );
    drugie.flush(PISMO);
    await vi.waitFor(() => expect(nawigacja).toHaveBeenCalledWith(['/windykacja', 'n1']));
    http.verify();
  });
});
