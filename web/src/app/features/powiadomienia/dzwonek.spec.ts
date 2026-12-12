import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Dzwonek, POWIADOMIENIA_ODSWIEZANIE_MS } from './dzwonek';

describe('Dzwonek powiadomień', () => {
  function start() {
    TestBed.configureTestingModule({
      imports: [Dzwonek],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: POWIADOMIENIA_ODSWIEZANIE_MS, useValue: 0 },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Dzwonek);
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje licznik nieprzeczytanych i opisuje go dla czytników ekranu', async () => {
    const { http, fixture, el } = start();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(4);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="licznik"]')?.textContent?.trim()).toBe('4');
    expect(el.querySelector('a')?.getAttribute('aria-label')).toContain('4');
    expect(el.querySelector('a')?.getAttribute('href')).toBe('/powiadomienia');
  });

  it('nie pokazuje licznika przy zerze i znosi błąd odpytywania', async () => {
    const { http, fixture, el } = start();
    http.expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych').flush(0);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="licznik"]')).toBeNull();

    TestBed.resetTestingModule();
    const blad = start();
    blad.http
      .expectOne('/api/v1/powiadomienia/liczba-nieprzeczytanych')
      .flush({}, { status: 403, statusText: 'Forbidden' });
    await blad.fixture.whenStable();
    blad.fixture.detectChanges();
    expect(blad.el.querySelector('a')).toBeTruthy();
  });
});
