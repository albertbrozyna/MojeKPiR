import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AkcjeWlasne } from './akcje-wlasne';

const KATALOG = [{ kod: 'kontrahent', nazwa: 'Kontrahent', akcje: [] }];
const AKCJA = {
  id: 'a1',
  typZasobu: 'kontrahent',
  kod: 'powiadom',
  etykieta: 'Powiadom',
  typHandlera: 'webhook',
  konfiguracja: { url: 'https://hooks.example.com/x' },
  wlaczona: true,
  maSekret: true,
};

describe('AkcjeWlasne (edytor webhooków)', () => {
  async function start(lista: unknown[] = []) {
    TestBed.configureTestingModule({
      imports: [AkcjeWlasne],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AkcjeWlasne);
    fixture.detectChanges();
    http.expectOne('/api/v1/akcje/katalog').flush(KATALOG);
    await fixture.whenStable();
    http.expectOne('/api/v1/akcje/wlasne').flush(lista);
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  function wpisz(el: HTMLElement, nazwa: string, wartosc: string) {
    const input = el.querySelector(`input[formcontrolname="${nazwa}"]`) as HTMLInputElement;
    input.value = wartosc;
    input.dispatchEvent(new Event('input'));
  }

  it('pokazuje listę akcji własnych', async () => {
    const { el, http } = await start([AKCJA]);
    expect(el.textContent).toContain('Powiadom');
    expect(el.textContent).toContain('powiadom');
    http.verify();
  });

  it('nie wysyła formularza z adresem innym niż https', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'kod', 'nowa');
    wpisz(el, 'etykieta', 'Nowa');
    wpisz(el, 'url', 'http://example.com');
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    http.expectNone('/api/v1/akcje/wlasne');
    http.verify();
  });

  it('tworzy akcję webhook i pokazuje sekret jednorazowo', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'kod', 'powiadom');
    wpisz(el, 'etykieta', 'Powiadom');
    wpisz(el, 'url', 'https://hooks.example.com/x');
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    const req = http.expectOne('/api/v1/akcje/wlasne');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      typZasobu: 'kontrahent',
      kod: 'powiadom',
      etykieta: 'Powiadom',
      typHandlera: 'webhook',
      konfiguracja: { url: 'https://hooks.example.com/x' },
      wlaczona: true,
    });
    req.flush({ akcja: AKCJA, sekret: 'tajny-123' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    http.expectOne('/api/v1/akcje/wlasne').flush([AKCJA]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="sekret"]')?.textContent).toBe('tajny-123');
    (Array.from(el.querySelectorAll('.sekret button'))[0] as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="sekret"]')).toBeNull();
  });

  it('edycja używa PUT i nie pozwala zmienić kodu', async () => {
    const { el, http, fixture } = await start([AKCJA]);
    const edytuj = Array.from(el.querySelectorAll('li button')).find((b) =>
      b.textContent?.includes('Edytuj'),
    ) as HTMLButtonElement;
    edytuj.click();
    fixture.detectChanges();
    expect((el.querySelector('input[formcontrolname="kod"]') as HTMLInputElement).disabled).toBe(
      true,
    );
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    const req = http.expectOne('/api/v1/akcje/wlasne/a1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.kod).toBe('powiadom');
    req.flush(AKCJA);
    await fixture.whenStable();
    http.expectOne('/api/v1/akcje/wlasne').flush([AKCJA]);
  });

  it('pokazuje błąd serwera (np. host spoza allowlisty)', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'kod', 'x');
    wpisz(el, 'etykieta', 'X');
    wpisz(el, 'url', 'https://evil.example.com/x');
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/akcje/wlasne')
      .flush({ title: 'Host niedozwolony.' }, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Host niedozwolony.');
  });
});
