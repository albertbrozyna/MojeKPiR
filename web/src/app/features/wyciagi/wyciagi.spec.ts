import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Wyciagi } from './wyciagi';

const RACHUNEK = { id: 'r1', ibanMaskowany: 'PL61 **** 2491', nazwaBanku: null, waluta: 'PLN' };
const PARSERY = [
  { kod: 'csv', nazwa: 'CSV', wymagaProfilu: true },
  { kod: 'mt940', nazwa: 'MT940', wymagaProfilu: false },
];
const TRANSAKCJA = {
  id: 't1',
  importId: 'i1',
  rachunekFirmyId: 'r1',
  lp: 1,
  dataKsiegowania: '2026-12-01',
  dataOperacji: null,
  kwota: '-100.50',
  waluta: 'PLN',
  kontrahentNazwa: 'ACME',
  kontrahentIbanMaskowany: 'PL** 1234',
  tytul: 'Faktura',
  referencja: null,
  saldoPo: '900.00',
};
const PODGLAD = {
  parser: 'mt940',
  waluta: 'PLN',
  okresOd: '2026-12-01',
  okresDo: '2026-12-05',
  saldoPoczatkowe: '1000.00',
  saldoKoncowe: '900.00',
  liczbaTransakcji: 2,
  liczbaNowych: 1,
  liczbaDuplikatow: 1,
  sumaUznan: '0',
  sumaObciazen: '100.50',
  istniejacyImportId: null,
  ostrzezenia: ['Saldo nie zgadza się z poprzednim importem.'],
  transakcje: [
    {
      lp: 1,
      dataKsiegowania: '2026-12-01',
      dataOperacji: null,
      kwota: '-100.50',
      waluta: 'PLN',
      kontrahentNazwa: 'ACME',
      kontrahentIbanMaskowany: null,
      tytul: 'F',
      referencja: null,
      saldoPo: '900.00',
      duplikat: false,
    },
    {
      lp: 2,
      dataKsiegowania: '2026-12-02',
      dataOperacji: null,
      kwota: '-1.00',
      waluta: 'PLN',
      kontrahentNazwa: null,
      kontrahentIbanMaskowany: null,
      tytul: null,
      referencja: null,
      saldoPo: null,
      duplikat: true,
    },
  ],
  obcieto: false,
};

const tick = () => new Promise<void>((r) => setTimeout(r));

describe('Wyciagi (ekran)', () => {
  async function start() {
    TestBed.configureTestingModule({
      imports: [Wyciagi],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Wyciagi);
    fixture.detectChanges();
    http.expectOne('/api/v1/firma/rachunki').flush([RACHUNEK]);
    http.expectOne('/api/v1/wyciagi/parsery').flush(PARSERY);
    http.expectOne('/api/v1/wyciagi/profile-csv').flush([]);
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/wyciagi' && r.method === 'GET')
      .flush({ items: [], nextCursor: null });
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/wyciagi/transakcje')
      .flush({ items: [TRANSAKCJA], nextCursor: 'abc' });
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  function ustawSelect(el: HTMLElement, testid: string, wartosc: string) {
    const s = el.querySelector(`[data-testid="${testid}"]`) as HTMLSelectElement;
    s.value = wartosc;
    s.dispatchEvent(new Event('change'));
  }

  function wybierzPlik(el: HTMLElement) {
    const input = el.querySelector('[data-testid="plik"]') as HTMLInputElement;
    Object.defineProperty(input, 'files', {
      value: [new File([':20:X'], 'wyciag.sta', { type: 'text/plain' })],
    });
    input.dispatchEvent(new Event('change'));
  }

  it('pokazuje transakcje i dociąga kolejną stronę kursorem', async () => {
    const { http, fixture, el } = await start();
    expect(el.querySelectorAll('[data-testid="transakcja"]').length).toBe(1);
    (el.querySelector('[data-testid="wiecej"]') as HTMLButtonElement).click();
    const r = http.expectOne((x) => x.url === '/api/v1/wyciagi/transakcje');
    expect(r.request.params.get('kursor')).toBe('abc');
    r.flush({ items: [{ ...TRANSAKCJA, id: 't2' }], nextCursor: null });
    await tick();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="transakcja"]').length).toBe(2);
    expect(el.querySelector('[data-testid="wiecej"]')).toBeNull();
  });

  it('filtry trafiają do zapytania', async () => {
    const { http, el } = await start();
    const q = el.querySelector('[data-testid="f-q"]') as HTMLInputElement;
    q.value = 'acme';
    q.dispatchEvent(new Event('input'));
    ustawSelect(el, 'f-kierunek', 'wydatek');
    const reqs = http.match((x) => x.url === '/api/v1/wyciagi/transakcje');
    const ostatni = reqs[reqs.length - 1]!;
    expect(ostatni.request.params.get('kierunek')).toBe('wydatek');
    reqs.forEach((r) => r.flush({ items: [], nextCursor: null }));
  });

  it('wymaga rachunku i pliku przed podglądem', async () => {
    const { fixture, el } = await start();
    (el.querySelector('[data-testid="podglad"]') as HTMLButtonElement).click();
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="blad"]')).not.toBeNull();
  });

  it('podgląd, potwierdzenie ostrzeżeń i zatwierdzenie wysyłają multipart', async () => {
    const { http, fixture, el } = await start();
    ustawSelect(el, 'rachunek', 'r1');
    ustawSelect(el, 'parser', 'mt940');
    wybierzPlik(el);
    fixture.detectChanges();
    (el.querySelector('[data-testid="podglad"]') as HTMLButtonElement).click();
    const p = http.expectOne('/api/v1/wyciagi/podglad');
    const f = p.request.body as FormData;
    expect(f.get('rachunekId')).toBe('r1');
    expect(f.get('parser')).toBe('mt940');
    expect(f.get('plik')).toBeInstanceOf(File);
    p.flush(PODGLAD);
    await tick();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="podglad-wiersz"]').length).toBe(2);
    expect(el.querySelector('[data-testid="ostrzezenie"]')).not.toBeNull();

    const cb = el.querySelector('[data-testid="potwierdz"]') as HTMLInputElement;
    cb.checked = true;
    cb.dispatchEvent(new Event('change'));
    (el.querySelector('[data-testid="zatwierdz"]') as HTMLButtonElement).click();
    const z = http.expectOne((x) => x.url === '/api/v1/wyciagi' && x.method === 'POST');
    expect((z.request.body as FormData).get('potwierdzOstrzezenia')).toBe('true');
    z.flush({
      import: { id: 'i1', liczbaTransakcji: 1, liczbaPominietychDuplikatow: 1 },
      powtorzony: false,
      ostrzezenia: [],
      uwagaZalacznik: null,
    });
    await tick();
    http
      .expectOne((x) => x.url === '/api/v1/wyciagi' && x.method === 'GET')
      .flush({ items: [], nextCursor: null });
    await tick();
    http
      .expectOne((x) => x.url === '/api/v1/wyciagi/transakcje')
      .flush({ items: [], nextCursor: null });
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="podglad-karta"]')).toBeNull();
    expect(el.querySelector('[data-testid="komunikat"]')).not.toBeNull();
  });

  it('pokazuje błąd serwera z podglądu', async () => {
    const { http, fixture, el } = await start();
    ustawSelect(el, 'rachunek', 'r1');
    wybierzPlik(el);
    (el.querySelector('[data-testid="podglad"]') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/wyciagi/podglad')
      .flush(
        { title: 'x', detail: 'Rachunek z pliku nie zgadza się.' },
        { status: 422, statusText: 'Unprocessable' },
      );
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="blad"]')?.textContent).toContain('nie zgadza');
  });

  it('edytor profilu CSV zapisuje mapowanie', async () => {
    const { http, fixture, el } = await start();
    const nazwa = el.querySelector('[data-testid="profil-nazwa"]') as HTMLInputElement;
    nazwa.value = 'Bank X';
    nazwa.dispatchEvent(new Event('input'));
    const d = el.querySelector('[data-testid="map-kolumnaDataKsiegowania"]') as HTMLInputElement;
    d.value = 'Data';
    d.dispatchEvent(new Event('input'));
    const k = el.querySelector('[data-testid="map-kolumnaKwota"]') as HTMLInputElement;
    k.value = 'Kwota';
    k.dispatchEvent(new Event('input'));
    (el.querySelector('[data-testid="zapisz-profil"]') as HTMLButtonElement).click();
    const r = http.expectOne('/api/v1/wyciagi/profile-csv');
    expect(r.request.method).toBe('POST');
    expect(r.request.body.nazwa).toBe('Bank X');
    expect(r.request.body.mapowanie.kolumnaDataKsiegowania).toBe('Data');
    expect(r.request.body.mapowanie.kolumnaKwota).toBe('Kwota');
    r.flush({ id: 'p1', nazwa: 'Bank X', mapowanie: r.request.body.mapowanie, utworzonoO: '' });
    await tick();
    http.expectOne('/api/v1/wyciagi/profile-csv').flush([]);
    await tick();
    expect(fixture.nativeElement).toBeTruthy();
  });
});
