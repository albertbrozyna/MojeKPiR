import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { sprawdzPlik } from '../../core/zalaczniki/zalaczniki.service';
import { ZalacznikiPanel } from './zalaczniki-panel';

const ID = '11111111-1111-1111-1111-111111111111';
const LISTA_URL = `/api/v1/zalaczniki?wlascicielTyp=kontrahent&wlascicielId=${ID}`;

const [LISTA_AKCJA, DODAJ_AKCJA]: [AkcjaZasobu, AkcjaZasobu] = [
  {
    id: 'zalaczniki',
    label: 'Załączniki',
    method: 'GET',
    href: LISTA_URL,
    enabled: true,
    disabledReason: null,
  },
  {
    id: 'dodaj-zalacznik',
    label: 'Dodaj załącznik',
    method: 'POST',
    href: '/api/v1/zalaczniki',
    enabled: true,
    disabledReason: null,
  },
];

const ZAL = {
  id: 'z1',
  wlascicielTyp: 'kontrahent',
  wlascicielId: ID,
  nazwa: 'umowa.pdf',
  aktualnaWersja: 2,
  typTresci: 'application/pdf',
  rozmiar: 2048,
  sha256: 'abc',
  statusSkanu: 'Nieprzeskanowany',
  usuniety: false,
  retencjaDo: null,
  utworzonoO: '2026-12-12T10:00:00Z',
};

function podstaw(input: HTMLInputElement, plik: File): void {
  Object.defineProperty(input, 'files', { value: [plik], configurable: true });
}

describe('ZalacznikiPanel', () => {
  async function start(akcje: AkcjaZasobu[], lista: unknown[] = [ZAL]) {
    TestBed.configureTestingModule({
      imports: [ZalacznikiPanel],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(ZalacznikiPanel);
    const ref: ComponentRef<ZalacznikiPanel> = fixture.componentRef;
    ref.setInput('wlascicielTyp', 'kontrahent');
    ref.setInput('wlascicielId', ID);
    ref.setInput('akcje', akcje);
    fixture.detectChanges();
    if (akcje.some((a) => a.id === 'zalaczniki' && a.enabled)) {
      await fixture.whenStable();
      http.expectOne(LISTA_URL).flush({ items: lista, nextCursor: null });
      await fixture.whenStable();
    }
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('bez akcji „Załączniki” nie renderuje panelu i nie wywołuje API', async () => {
    const { el, http } = await start([DODAJ_AKCJA]);
    expect(el.querySelector('section')).toBeNull();
    http.verify();
  });

  it('wyświetla listę z ostrzeżeniem dla nieprzeskanowanego pliku', async () => {
    const { el, http } = await start([LISTA_AKCJA, DODAJ_AKCJA]);
    expect(el.textContent).toContain('umowa.pdf');
    expect(el.textContent).toContain('v2');
    expect(el.querySelector('.ostrzezenie')?.textContent).toContain('Nieprzeskanowany');
    http.verify();
  });

  it('wyłączona akcja „Dodaj załącznik” pokazuje powód i blokuje wysyłanie', async () => {
    const wylaczona = {
      ...DODAJ_AKCJA,
      enabled: false,
      disabledReason: 'Kontrahent jest zarchiwizowany.',
    };
    const { el } = await start([LISTA_AKCJA, wylaczona]);
    expect(el.textContent).toContain('Kontrahent jest zarchiwizowany.');
    expect(el.querySelector('input[type="file"][accept]:not(.ukryty)')).toBeNull();
  });

  it('odrzuca po stronie klienta plik ponad limitem i nie wysyła żądania', async () => {
    const { el, http, fixture } = await start([LISTA_AKCJA, DODAJ_AKCJA]);
    const input = el.querySelector('.strefa input[type="file"]') as HTMLInputElement;
    const duzy = new File([new Uint8Array(1)], 'duzy.pdf', { type: 'application/pdf' });
    Object.defineProperty(duzy, 'size', { value: 11 * 1024 * 1024 });
    podstaw(input, duzy);
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('za duży');
    http.expectNone('/api/v1/zalaczniki');
  });

  it('wysyła plik jako multipart (pola przed plikiem) i odświeża listę', async () => {
    const { el, http, fixture } = await start([LISTA_AKCJA, DODAJ_AKCJA], []);
    const input = el.querySelector('.strefa input[type="file"]') as HTMLInputElement;
    podstaw(input, new File(['%PDF-1.4'], 'nowy.pdf', { type: 'application/pdf' }));
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    const req = http.expectOne('/api/v1/zalaczniki');
    expect(req.request.method).toBe('POST');
    const klucze = Array.from((req.request.body as FormData).keys());
    expect(klucze).toEqual(['wlascicielTyp', 'wlascicielId', 'plik']);
    expect((req.request.body as FormData).get('wlascicielId')).toBe(ID);
    req.flush({ ...ZAL, nazwa: 'nowy.pdf' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    http.expectOne(LISTA_URL).flush({ items: [ZAL], nextCursor: null });
  });

  it('pokazuje komunikat dla 415 z serwera', async () => {
    const { el, http, fixture } = await start([LISTA_AKCJA, DODAJ_AKCJA], []);
    const input = el.querySelector('.strefa input[type="file"]') as HTMLInputElement;
    podstaw(input, new File(['x'], 'a.png', { type: 'image/png' }));
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    http.expectOne('/api/v1/zalaczniki').flush({}, { status: 415, statusText: 'Unsupported' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Niedozwolony typ');
  });

  it('pokazuje usunięte po przełączeniu i pozwala przywrócić', async () => {
    const { el, http, fixture } = await start([LISTA_AKCJA, DODAJ_AKCJA]);
    const cb = el.querySelector('mat-checkbox input') as HTMLInputElement;
    cb.click();
    await fixture.whenStable();
    http
      .expectOne(`${LISTA_URL}&usuniete=true`)
      .flush({ items: [{ ...ZAL, usuniety: true }], nextCursor: null });
    await fixture.whenStable();
    fixture.detectChanges();
    const przywroc = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Przywróć'),
    ) as HTMLButtonElement;
    przywroc.click();
    http
      .expectOne(`/api/v1/zalaczniki/${ZAL.id}/przywroc`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne(`${LISTA_URL}&usuniete=true`).flush({ items: [], nextCursor: null });
  });

  it('zapisuje retencję przez PUT', async () => {
    const { el, http, fixture } = await start([LISTA_AKCJA, DODAJ_AKCJA]);
    const wersje = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Wersje i retencja'),
    ) as HTMLButtonElement;
    wersje.click();
    http.expectOne(`/api/v1/zalaczniki/${ZAL.id}`).flush({ ...ZAL, wersje: [] });
    await fixture.whenStable();
    fixture.detectChanges();
    const data = el.querySelector('input[type="date"]') as HTMLInputElement;
    data.value = '2031-12-31';
    data.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const zapisz = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Zapisz retencję'),
    ) as HTMLButtonElement;
    zapisz.click();
    const req = http.expectOne(`/api/v1/zalaczniki/${ZAL.id}/retencja`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ retencjaDo: '2031-12-31' });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne(LISTA_URL).flush({ items: [ZAL], nextCursor: null });
  });
});

describe('sprawdzPlik', () => {
  it('akceptuje dozwolony typ i rozmiar', () => {
    expect(sprawdzPlik({ name: 'a.pdf', type: 'application/pdf', size: 100 })).toBeNull();
  });
  it('odrzuca pusty, za duży i niedozwolony typ', () => {
    expect(sprawdzPlik({ name: 'a.pdf', type: 'application/pdf', size: 0 })).toContain('pusty');
    expect(sprawdzPlik({ name: 'a.pdf', type: 'application/pdf', size: 99_999_999 })).toContain(
      'duży',
    );
    expect(sprawdzPlik({ name: 'a.exe', type: 'application/x-msdownload', size: 5 })).toContain(
      'typ',
    );
  });
  it('pusty typ przeglądarki zostawia decyzję serwerowi', () => {
    expect(sprawdzPlik({ name: 'a.txt', type: '', size: 5 })).toBeNull();
  });
});
