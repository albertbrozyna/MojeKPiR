import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Wymiana } from './wymiana';

const KATALOG = {
  encje: [
    {
      kod: 'kontrahenci',
      nazwa: 'Kontrahenci',
      import: true,
      eksport: true,
      pola: [
        {
          klucz: 'nazwa',
          etykieta: 'Nazwa',
          typ: 'text',
          wymagane: true,
          tozsamosc: false,
          poleWlasne: false,
          opcje: null,
          podpowiedz: null,
        },
        {
          klucz: 'identyfikator',
          etykieta: 'NIP',
          typ: 'text',
          wymagane: false,
          tozsamosc: true,
          poleWlasne: false,
          opcje: null,
          podpowiedz: null,
        },
      ],
      filtry: [],
    },
  ],
  formaty: [
    {
      kod: 'csv',
      nazwa: 'CSV',
      odczyt: true,
      zapis: true,
      typTresci: 'text/csv',
      rozszerzenie: 'csv',
    },
    {
      kod: 'json',
      nazwa: 'JSON',
      odczyt: true,
      zapis: true,
      typTresci: 'application/json',
      rozszerzenie: 'json',
    },
  ],
  limity: {
    maksRozmiarBajtow: 1000,
    maksWierszy: 10,
    maksWierszyEksportuSynchronicznego: 5,
    separatory: ['auto', ';'],
    kodowania: ['auto', 'utf-8'],
  },
};
const ROZPOZNANY = {
  format: 'csv',
  kodowanie: 'utf-8',
  naglowki: ['Firma', 'NIP'],
  liczbaKolumn: 2,
  liczbaWierszy: 2,
  probka: [['Alfa', '5260250274']],
  sugerowaneMapowanie: { Firma: 'nazwa', NIP: 'identyfikator' },
  encjaZPliku: null,
};
const RAPORT = {
  encja: 'kontrahenci',
  format: 'csv',
  kodowanie: 'utf-8',
  tryb: 'pomin',
  naglowki: ['Firma', 'NIP'],
  mapowanie: {},
  liczbaWierszy: 2,
  nowe: 1,
  aktualizacje: 0,
  duplikatyWBazie: 0,
  duplikatyWPliku: 0,
  bledne: 1,
  puste: 0,
  bledy: [{ wiersz: 2, pole: 'identyfikator', kod: 'nip', komunikat: 'Niepoprawny NIP.' }],
  bledyObciete: false,
  probka: [],
  ostrzezenia: [],
  poprzedniImportId: null,
  moznaZatwierdzic: false,
};
const tick = () => new Promise<void>((r) => setTimeout(r));

describe('Wymiana (kreator)', () => {
  async function start() {
    TestBed.configureTestingModule({
      imports: [Wymiana],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Wymiana);
    fixture.detectChanges();
    http.expectOne('/api/v1/wymiana/katalog').flush(KATALOG);
    http.expectOne('/api/v1/wymiana/profile').flush([]);
    await tick();
    http.expectOne('/api/v1/wymiana/importy').flush({ items: [], nextCursor: null });
    http.expectOne('/api/v1/wymiana/eksport/zadania').flush({ items: [], nextCursor: null });
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  function wybierzPlik(el: HTMLElement) {
    const input = el.querySelector('[data-testid="imp-plik"]') as HTMLInputElement;
    Object.defineProperty(input, 'files', {
      value: [new File(['Firma;NIP'], 'k.csv', { type: 'text/csv' })],
    });
    input.dispatchEvent(new Event('change'));
  }

  const klik = (el: HTMLElement, id: string) =>
    (el.querySelector(`[data-testid="${id}"]`) as HTMLButtonElement).click();

  it('wymaga pliku przed rozpoznaniem', async () => {
    const { fixture, el } = await start();
    klik(el, 'rozpoznaj');
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="blad"]')).not.toBeNull();
  });

  it('prowadzi przez rozpoznanie, mapowanie, podgląd z błędami i zatwierdzenie z kluczem idempotencji', async () => {
    const { http, fixture, el } = await start();
    wybierzPlik(el);
    klik(el, 'rozpoznaj');
    const r = http.expectOne('/api/v1/wymiana/import/rozpoznaj');
    const f = r.request.body as FormData;
    expect(f.get('encja')).toBe('kontrahenci');
    expect(f.get('plik')).toBeInstanceOf(File);
    r.flush(ROZPOZNANY);
    await tick();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="map-wiersz"]').length).toBe(2);
    const sel = el.querySelector('[data-testid="map-NIP"]') as HTMLSelectElement;
    expect(sel.value).toBe('identyfikator');

    klik(el, 'podglad');
    const p = http.expectOne('/api/v1/wymiana/import/podglad');
    expect(JSON.parse((p.request.body as FormData).get('mapowanie') as string)).toEqual({
      Firma: 'nazwa',
      NIP: 'identyfikator',
    });
    p.flush(RAPORT);
    await tick();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="blad-wiersza"]').length).toBe(1);
    expect((el.querySelector('[data-testid="zatwierdz"]') as HTMLButtonElement).disabled).toBe(
      true,
    );

    const cb = el.querySelector('[data-testid="pomin-bledne"]') as HTMLInputElement;
    cb.checked = true;
    cb.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    klik(el, 'zatwierdz');
    const z = http.expectOne((x) => x.url === '/api/v1/wymiana/import' && x.method === 'POST');
    expect(z.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect((z.request.body as FormData).get('pominBledne')).toBe('true');
    z.flush({
      import: { id: 'i1', utworzono: 1, zaktualizowano: 0, pominieto: 1 },
      powtorzony: false,
    });
    await tick();
    http.expectOne('/api/v1/wymiana/importy').flush({ items: [], nextCursor: null });
    http.expectOne('/api/v1/wymiana/eksport/zadania').flush({ items: [], nextCursor: null });
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="wynik"]')?.textContent).toContain('1');
  });

  it('pokazuje błąd serwera z rozpoznania', async () => {
    const { http, fixture, el } = await start();
    wybierzPlik(el);
    klik(el, 'rozpoznaj');
    http
      .expectOne('/api/v1/wymiana/import/rozpoznaj')
      .flush(
        { title: 'x', detail: 'Plik jest za duży.' },
        { status: 413, statusText: 'Too Large' },
      );
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="blad"]')?.textContent).toContain('za duży');
  });

  it('zleca eksport w tle i pozwala pobrać gotowe zadanie', async () => {
    const { http, fixture, el } = await start();
    const q = el.querySelector('[data-testid="eks-q"]') as HTMLInputElement;
    q.value = 'alfa';
    q.dispatchEvent(new Event('input'));
    klik(el, 'zlec');
    const z = http.expectOne('/api/v1/wymiana/eksport/zadania');
    expect(z.request.method).toBe('POST');
    expect(z.request.body).toEqual({ encja: 'kontrahenci', format: 'csv', filtry: { q: 'alfa' } });
    z.flush({ id: 'z1', encja: 'kontrahenci', format: 'csv', status: 'oczekuje' });
    await tick();
    http
      .expectOne((x) => x.url === '/api/v1/wymiana/eksport/zadania' && x.method === 'GET')
      .flush({
        items: [
          { id: 'z1', encja: 'kontrahenci', format: 'csv', status: 'gotowy', nazwaPliku: 'k.csv' },
        ],
        nextCursor: null,
      });
    await tick();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="zadanie"]').length).toBe(1);
    expect(el.querySelector('[data-testid="pobierz-zadanie"]')).not.toBeNull();
  });
});
