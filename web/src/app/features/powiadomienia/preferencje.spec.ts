import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PreferencjePowiadomienStrona } from './preferencje';

const KANALY = [
  { kod: 'email', nazwa: 'E-mail', obowiazkowy: false },
  { kod: 'in-app', nazwa: 'Skrzynka w aplikacji', obowiazkowy: true },
];

const tick = () => new Promise<void>((resolve) => setTimeout(resolve));

describe('Preferencje powiadomień', () => {
  async function start() {
    TestBed.configureTestingModule({
      imports: [PreferencjePowiadomienStrona],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(PreferencjePowiadomienStrona);
    fixture.detectChanges();
    http.expectOne('/api/v1/powiadomienia/kanaly').flush(KANALY);
    http.expectOne('/api/v1/powiadomienia/preferencje').flush({
      kanaly: ['in-app'],
      tryb: 'Natychmiast',
      wyciszoneTypy: ['kalendarz.termin-zrodla'],
    });
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('wczytuje preferencje, blokuje kanał obowiązkowy i zapisuje zmiany', async () => {
    const { http, fixture, el } = await start();
    const skrzynka = el.querySelector('[data-kanal="in-app"] input') as HTMLInputElement;
    expect(skrzynka.disabled).toBe(true);
    expect(skrzynka.checked).toBe(true);
    const wyciszone = el.querySelector('input[formcontrolname="wyciszone"]') as HTMLInputElement;
    expect(wyciszone.value).toBe('kalendarz.termin-zrodla');

    (el.querySelector('[data-kanal="email"] input') as HTMLInputElement).click();
    wyciszone.value = 'a.typ  b.typ';
    wyciszone.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    (el.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await tick();

    const put = http.expectOne('/api/v1/powiadomienia/preferencje');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({
      kanaly: ['in-app', 'email'],
      tryb: 'Natychmiast',
      wyciszoneTypy: ['a.typ', 'b.typ'],
    });
    put.flush({
      kanaly: ['email', 'in-app'],
      tryb: 'Natychmiast',
      wyciszoneTypy: ['a.typ', 'b.typ'],
    });
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="komunikat"]')?.textContent).toContain('Zapisano');
  });
});
