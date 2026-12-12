import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Webhooki } from './webhooki';

const TYPY = ['kontrahenci.created.v1', 'kontrahenci.changed.v1'];
const WEBHOOK = {
  id: 'w1',
  nazwa: 'ERP',
  url: 'https://hooks.example.com/x',
  typyZdarzen: ['kontrahenci.created.v1'],
  aktywna: true,
  utworzonoO: '2026-12-12T10:00:00Z',
  sekretZmienionoO: '2026-12-12T10:00:00Z',
};
const DOSTAWA = {
  id: 'd1',
  subskrypcjaId: 'w1',
  typZdarzenia: 'kontrahenci.created.v1',
  status: 'Martwa',
  proby: 6,
  kodHttp: 503,
  odpowiedz: 'Service Unavailable',
  test: false,
  utworzonoO: '2026-12-12T10:00:00Z',
  ostatniaProbaO: '2026-12-12T11:00:00Z',
  dostarczonoO: null,
};

describe('Webhooki (ekran administracji)', () => {
  async function start(lista: unknown[] = []) {
    TestBed.configureTestingModule({
      imports: [Webhooki],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Webhooki);
    fixture.detectChanges();
    http.expectOne('/api/v1/webhooki/typy-zdarzen').flush(TYPY);
    await fixture.whenStable();
    http.expectOne('/api/v1/webhooki').flush(lista);
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  function wpisz(el: HTMLElement, nazwa: string, wartosc: string) {
    const input = el.querySelector(`input[formcontrolname="${nazwa}"]`) as HTMLInputElement;
    input.value = wartosc;
    input.dispatchEvent(new Event('input'));
  }

  function przycisk(el: HTMLElement, tekst: string) {
    return Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes(tekst),
    ) as HTMLButtonElement;
  }

  it('pokazuje listę webhooków i obsługuje pustą listę', async () => {
    const { el, http } = await start([WEBHOOK]);
    expect(el.textContent).toContain('ERP');
    expect(el.textContent).toContain('kontrahenci.created.v1');
    http.verify();
    TestBed.resetTestingModule();
    const pusty = await start([]);
    expect(pusty.el.textContent).toContain('Brak webhooków.');
  });

  it('nie wysyła formularza z adresem innym niż https ani bez zdarzeń', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'nazwa', 'ERP');
    wpisz(el, 'url', 'http://example.com');
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    http.expectNone('/api/v1/webhooki');
    http.verify();
  });

  it('tworzy webhook i pokazuje sekret jednorazowo', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'nazwa', 'ERP');
    wpisz(el, 'url', 'https://hooks.example.com/x');
    (
      fixture.componentInstance as unknown as { form: { patchValue(v: object): void } }
    ).form.patchValue({
      typyZdarzen: ['kontrahenci.created.v1'],
    });
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    const req = http.expectOne('/api/v1/webhooki');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      nazwa: 'ERP',
      url: 'https://hooks.example.com/x',
      typyZdarzen: ['kontrahenci.created.v1'],
      aktywna: true,
    });
    req.flush(
      { subskrypcja: WEBHOOK, sekret: 'whsec_tajny' },
      { status: 201, statusText: 'Created' },
    );
    await fixture.whenStable();
    http.expectOne('/api/v1/webhooki').flush([WEBHOOK]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="sekret"]')?.textContent).toBe('whsec_tajny');
    (Array.from(el.querySelectorAll('.sekret button'))[0] as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="sekret"]')).toBeNull();
  });

  it('wysyła test-ping i raportuje wynik', async () => {
    const { el, http, fixture } = await start([WEBHOOK]);
    przycisk(el, 'Test').click();
    const req = http.expectOne('/api/v1/webhooki/w1/ping');
    expect(req.request.method).toBe('POST');
    req.flush({ ...DOSTAWA, status: 'Dostarczona', kodHttp: 200, test: true });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="komunikat"]')?.textContent).toContain('powodzeniem');
  });

  it('pokazuje dziennik dostaw, filtruje po statusie i ponawia dead-letter', async () => {
    const { el, http, fixture } = await start([WEBHOOK]);
    przycisk(el, 'Dostawy').click();
    http.expectOne('/api/v1/webhooki/w1/dostawy').flush([DOSTAWA]);
    await fixture.whenStable();
    fixture.detectChanges();
    const wiersze = el.querySelectorAll('[data-testid="dostawa"]');
    expect(wiersze.length).toBe(1);
    expect(wiersze[0]?.textContent).toContain('Martwa');
    expect(wiersze[0]?.textContent).toContain('Service Unavailable');

    przycisk(el, 'Ponów').click();
    const ponow = http.expectOne('/api/v1/webhooki/w1/dostawy/d1/ponow');
    expect(ponow.request.method).toBe('POST');
    ponow.flush(
      { ...DOSTAWA, status: 'Oczekuje', proby: 0 },
      { status: 202, statusText: 'Accepted' },
    );
    await fixture.whenStable();
    http.expectOne('/api/v1/webhooki/w1/dostawy').flush([{ ...DOSTAWA, status: 'Oczekuje' }]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="dostawa"]')?.textContent).toContain('Oczekuje');
    expect(przycisk(el, 'Ponów')).toBeUndefined();
  });

  it('edycja używa PUT', async () => {
    const { el, http, fixture } = await start([WEBHOOK]);
    przycisk(el, 'Edytuj').click();
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    const req = http.expectOne('/api/v1/webhooki/w1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.nazwa).toBe('ERP');
    req.flush(WEBHOOK);
    await fixture.whenStable();
    http.expectOne('/api/v1/webhooki').flush([WEBHOOK]);
  });

  it('pokazuje błąd serwera (np. host spoza allowlisty)', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'nazwa', 'X');
    wpisz(el, 'url', 'https://evil.example.com/x');
    (
      fixture.componentInstance as unknown as { form: { patchValue(v: object): void } }
    ).form.patchValue({
      typyZdarzen: ['kontrahenci.created.v1'],
    });
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/webhooki')
      .flush({ title: 'Host niedozwolony.' }, { status: 422, statusText: 'Unprocessable Entity' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Host niedozwolony.');
  });
});
