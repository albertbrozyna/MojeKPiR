import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { PowiadomieniaStrona } from './powiadomienia';

const NOWE = {
  id: 'p1',
  typ: 'kalendarz.termin-wlasny',
  tytul: 'Termin za 3 dni: Rata',
  tresc: '2026-03-10 — Rata',
  poziom: 'Ostrzezenie',
  link: '/kalendarz',
  utworzonoO: '2026-03-07T08:00:00Z',
  przeczytanoO: null,
  przeczytane: false,
};
const STARE = {
  ...NOWE,
  id: 'p2',
  tytul: 'Stare',
  przeczytanoO: '2026-03-08T08:00:00Z',
  przeczytane: true,
  link: null,
};

const tick = () => new Promise<void>((resolve) => setTimeout(resolve));

describe('Skrzynka powiadomień', () => {
  async function start(lista: unknown[], licznik = 1) {
    TestBed.configureTestingModule({
      imports: [PowiadomieniaStrona],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(PowiadomieniaStrona);
    fixture.detectChanges();
    http.expectOne((r) => r.url === '/api/v1/powiadomienia').flush(lista);
    await tick();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(licznik);
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  function przycisk(el: HTMLElement, tekst: string) {
    return Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes(tekst),
    ) as HTMLButtonElement;
  }

  it('pokazuje powiadomienia, wyróżnia nieprzeczytane i linkuje ścieżką względną', async () => {
    const { el } = await start([NOWE, STARE]);
    const pozycje = el.querySelectorAll('[data-testid="powiadomienie"]');
    expect(pozycje.length).toBe(2);
    expect(pozycje[0]?.classList).toContain('nowe');
    expect(pozycje[1]?.classList).not.toContain('nowe');
    expect(pozycje[0]?.querySelector('a')?.getAttribute('href')).toBe('/kalendarz');
    expect(pozycje[1]?.querySelector('a')).toBeNull();
  });

  it('oznacza pojedyncze powiadomienie jako przeczytane i odświeża listę oraz licznik', async () => {
    const { el, http } = await start([NOWE]);
    przycisk(el, 'Przeczytane').click();
    await tick();
    const post = http.expectOne('/api/v1/powiadomienia/p1/przeczytane');
    expect(post.request.method).toBe('POST');
    post.flush({ ...NOWE, przeczytane: true });
    await tick();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(0);
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/powiadomienia')
      .flush([{ ...NOWE, przeczytane: true }]);
    await tick();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(0);
    await tick();
    http.verify();
  });

  it('oznacza wszystkie jako przeczytane i usuwa pojedyncze powiadomienie', async () => {
    const { el, http, fixture } = await start([NOWE, STARE]);
    przycisk(el, 'Oznacz wszystkie').click();
    await tick();
    const wszystkie = http.expectOne('/api/v1/powiadomienia/przeczytane');
    expect(wszystkie.request.method).toBe('POST');
    wszystkie.flush(1);
    await tick();
    http.expectOne((r) => r.url === '/api/v1/powiadomienia').flush([STARE]);
    await tick();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(0);
    await tick();
    fixture.detectChanges();

    przycisk(el, 'Usuń').click();
    await tick();
    const del = http.expectOne('/api/v1/powiadomienia/p2');
    expect(del.request.method).toBe('DELETE');
    del.flush(null, { status: 204, statusText: 'No Content' });
    await tick();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(0);
    await tick();
    http.expectOne((r) => r.url === '/api/v1/powiadomienia').flush([]);
    await tick();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(0);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Brak powiadomień.');
  });
});
