import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { KartaZalacznika } from '../../core/zalaczniki/zalaczniki.service';
import { ZalacznikKarta, tagiZTekstu } from './zalacznik-karta';
import { ZalacznikiLista } from './zalaczniki-lista';
import { ZalacznikiPoRetencji } from './zalaczniki-po-retencji';

const URL = '/api/v1/zalaczniki/z1';

const wersja = (numer: number, wKwarantannie = false) => ({
  numer,
  nazwa: `umowa-v${numer}.pdf`,
  typTresci: 'application/pdf',
  rozmiar: 2048,
  sha256: 'abc',
  statusSkanu: wKwarantannie ? 'Zainfekowany' : 'Czysty',
  dodanoO: '2026-12-12T10:00:00Z',
  wKwarantannie,
});

const KARTA: KartaZalacznika = {
  zalacznik: {
    id: 'z1',
    wlascicielTyp: 'kontrahent',
    wlascicielId: 'k1',
    nazwa: 'umowa.pdf',
    aktualnaWersja: 2,
    typTresci: 'application/pdf',
    rozmiar: 2048,
    sha256: 'abc',
    statusSkanu: 'Czysty',
    usuniety: false,
    retencjaDo: null,
    utworzonoO: '2026-12-12T10:00:00Z',
    wersje: [wersja(2), wersja(1, true)],
    opis: 'Najem',
    tagi: ['biuro', 'umowa'],
  },
  wlascicielNazwa: 'Kontrahent',
  wlascicielEtykieta: 'ACME',
  wlascicielSciezka: '/kontrahenci/k1',
  mozeZmieniac: true,
  retencjaTrwa: false,
  retencjaMinela: false,
  dozwoloneTypy: ['application/pdf'],
  maksRozmiarBajtow: 10485760,
};

const akcje = (enabled: boolean) =>
  ['pobierz', 'edytuj', 'nowa-wersja', 'skanuj', 'retencja', 'usun'].map((id) => ({
    id,
    label: `Akcja ${id}`,
    method: 'POST',
    href: `${URL}/${id}`,
    enabled,
    disabledReason: enabled ? null : 'Brak prawa',
  }));

describe('załączniki', () => {
  function konfiguruj() {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ id: 'z1' }) } },
        },
      ],
    });
    return TestBed.inject(HttpTestingController);
  }

  async function karta(enabled = true, dane = KARTA) {
    const http = konfiguruj();
    const fixture = TestBed.createComponent(ZalacznikKarta);
    fixture.detectChanges();
    http.expectOne(`${URL}/karta`).flush({ data: dane, _actions: akcje(enabled) });
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('tagi z tekstu: bez pustych i powtórzeń', () => {
    expect(tagiZTekstu(' Umowa, pilne ,, umowa ,')).toEqual(['Umowa', 'pilne']);
    expect(tagiZTekstu('  ')).toEqual([]);
  });

  it('pokazuje właściciela, tagi i nie pozwala pobrać wersji z kwarantanny', async () => {
    const { el, http } = await karta();
    expect(el.querySelector('h1')?.textContent).toContain('umowa.pdf');
    expect(el.querySelector('a[href="/kontrahenci/k1"]')?.textContent).toContain('ACME');
    expect(el.querySelector('[data-testid="kwarantanna"]')).not.toBeNull();
    expect(el.querySelector('[aria-label="Pobierz wersję 2"]')).not.toBeNull();
    expect(el.querySelector('[aria-label="Pobierz wersję 1"]')).toBeNull();
    expect(el.querySelector('mkp-action-bar')?.textContent).toContain('Akcja usun');
    expect(el.querySelector('mkp-action-bar')?.textContent).not.toContain('Akcja edytuj');
    http.verify();
  });

  it('zapisuje opis i tagi, a potem odświeża kartę', async () => {
    const { el, http, fixture } = await karta();
    const pole = el.querySelector<HTMLInputElement>('input[name="tagi"]')!;
    pole.value = 'umowa, 2027';
    pole.dispatchEvent(new Event('input'));
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const put = http.expectOne(`${URL}/tagi`);
    expect(put.request.body).toEqual({ tagi: ['umowa', '2027'], opis: 'Najem' });
    put.flush(KARTA.zalacznik);
    await new Promise((r) => setTimeout(r));
    http.expectOne(`${URL}/karta`).flush({ data: KARTA, _actions: akcje(true) });
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    expect(el.querySelector('[role="status"]')?.textContent).toContain('Zapisano');
    http.verify();
  });

  it('bez prawa zapisu pola są zablokowane, a powód widoczny', async () => {
    const { el, fixture } = await karta(false);
    await fixture.whenStable();
    expect(el.querySelector<HTMLInputElement>('input[name="tagi"]')?.disabled).toBe(true);
    expect(el.querySelector('[data-testid="nowa-wersja"]')).toBeNull();
    expect(el.textContent).toContain('Brak prawa');
  });

  it('pobiera wskazaną wersję pod jej nazwą', async () => {
    const { el } = await karta();
    const pobierz = vi.spyOn(TestBed.inject(PlikiZSerwera), 'pobierz').mockResolvedValue();
    el.querySelector<HTMLButtonElement>('[aria-label="Pobierz wersję 2"]')!.click();
    expect(pobierz).toHaveBeenCalledWith(`${URL}/wersje/2/tresc`, 'umowa-v2.pdf');
  });

  it('skan starszej wersji i błąd serwera', async () => {
    const { el, http, fixture } = await karta();
    el.querySelector<HTMLButtonElement>('[aria-label="Przeskanuj wersję 1"]')!.click();
    http
      .expectOne((r) => r.url === `${URL}/skanuj` && r.params.get('wersja') === '1')
      .flush(
        { title: 'Skaner antywirusowy jest niedostępny.', code: 'zalaczniki.skaner_niedostepny' },
        { status: 422, statusText: 'Unprocessable' },
      );
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="blad"]')?.textContent).toContain('niedostępny');
    http.verify();
  });

  it('listy korzystają z metadanych serwera i prowadzą do karty', async () => {
    const http = konfiguruj();
    for (const [komponent, adres] of [
      [ZalacznikiLista, '/api/v1/zalaczniki'],
      [ZalacznikiPoRetencji, '/api/v1/zalaczniki/retencja/kandydaci'],
    ] as const) {
      const fixture = TestBed.createComponent<unknown>(komponent);
      fixture.detectChanges();
      http.expectOne(`${adres}/metadane-listy`).flush({
        columns: [
          { name: 'nazwa', label: 'Nazwa', type: 'text' },
          { name: 'rozmiar', label: 'Rozmiar', type: 'integer', format: 'bajty' },
        ],
        filters: [],
        sorts: [],
      });
      await new Promise((r) => setTimeout(r));
      http.expectOne(adres).flush({
        items: [{ id: 'z1', nazwa: 'umowa.pdf', rozmiar: 2048 }],
        nextCursor: null,
      });
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      expect(el.querySelector('td a')?.getAttribute('href')).toBe('/zalaczniki/z1');
      expect(el.textContent).toContain('2.0 KiB');
    }
  });
});
