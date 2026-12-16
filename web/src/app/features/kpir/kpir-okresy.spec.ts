import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirOkresy, etykietaStatusu, okresRrrrMm } from './kpir-okresy';

const tick = () => new Promise<void>((r) => setTimeout(r));

const okres = (miesiac: number, status: string) => ({
  rok: 2026,
  miesiac,
  status,
  robocze: 0,
  zaksiegowane: 3,
  zmienionoO: null,
  uzasadnienie: null,
});

describe('KpirOkresy', () => {
  it('formatuje okres i status', () => {
    expect(okresRrrrMm(2026, 3)).toBe('2026-03');
    expect(etykietaStatusu('Zamkniety')).toBe('Zamknięty');
  });

  async function start() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirOkresy);
    fixture.detectChanges();
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/okresy')
      .flush([okres(1, 'Otwarty'), okres(2, 'Zamkniety'), okres(3, 'Zablokowany')]);
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  const wiersz = (el: HTMLElement, n: number) =>
    el.querySelectorAll('tbody > tr')[n] as HTMLElement;
  const przycisk = (kontener: HTMLElement, tekst: string) =>
    Array.from(kontener.querySelectorAll('button')).find((b) => b.textContent?.includes(tekst));

  it('operacje zależą od statusu okresu, a odblokowanie wymaga uzasadnienia', async () => {
    const { http, fixture, el } = await start();
    expect(przycisk(wiersz(el, 0), 'Zamknij')).toBeDefined();
    expect(przycisk(wiersz(el, 0), 'Odblokuj')).toBeUndefined();
    expect(przycisk(wiersz(el, 1), 'Zablokuj')).toBeDefined();
    expect(przycisk(wiersz(el, 1), 'Odblokuj')).toBeDefined();
    expect(przycisk(wiersz(el, 2), 'Zablokuj')).toBeUndefined();

    przycisk(wiersz(el, 0), 'Zamknij')!.click();
    await tick();
    http.expectOne('/api/v1/kpir/okresy/2026/1/zamknij').flush(okres(1, 'Zamkniety'));
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/okresy').flush([okres(1, 'Zamkniety')]);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Okres zamknięty.');
  });

  it('odblokowanie: przycisk nieaktywny bez uzasadnienia, potem wywołanie z uzasadnieniem', async () => {
    const { http, fixture, el } = await start();
    przycisk(wiersz(el, 1), 'Odblokuj')!.click();
    fixture.detectChanges();
    await tick(); // ngModel ustawia wartość początkową asynchronicznie
    const formularz = el.querySelector('form.odblokuj') as HTMLFormElement;
    const wyslij = przycisk(formularz, 'Odblokuj okres')!;
    expect(wyslij.disabled).toBe(true);
    const input = formularz.querySelector('input') as HTMLInputElement;
    input.value = 'korekta błędu';
    input.dispatchEvent(new Event('input'));
    await tick();
    fixture.detectChanges();
    expect(przycisk(formularz, 'Odblokuj okres')!.disabled).toBe(false);
    formularz.dispatchEvent(new Event('submit'));
    await tick();
    const r = http.expectOne('/api/v1/kpir/okresy/2026/2/odblokuj');
    expect(r.request.body).toEqual({ uzasadnienie: 'korekta błędu' });
    r.flush(okres(2, 'Otwarty'));
    await tick();
    http.expectOne((x) => x.url === '/api/v1/kpir/okresy').flush([okres(2, 'Otwarty')]);
    await tick();
    http.verify();
  });
});
