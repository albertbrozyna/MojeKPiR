import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DostepBiura } from './dostep-biura';

const tick = () => new Promise<void>((resolve) => setTimeout(resolve));

describe('Dostęp biura (właściciel firmy)', () => {
  it('pokazuje powiązania, wylicza sufit bez roli Owner i odwołuje dostęp', async () => {
    TestBed.configureTestingModule({
      imports: [DostepBiura],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DostepBiura);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/dostep-biura/powiazania')
      .flush([
        {
          id: 'p1',
          biuroId: 'b1',
          tenantId: 't',
          biuroNazwa: 'Biuro X',
          klientNazwa: null,
          status: 'Zadane',
          zgodaKlientaO: null,
          zgodaBiuraO: '2026-01-01T00:00:00Z',
          odwolanoO: null,
          odwolalStrona: null,
          dozwoloneRole: [],
          utworzonoO: '2026-01-01T00:00:00Z',
        },
      ]);
    http.expectOne('/api/v1/dostep-biura/dziennik').flush([]);
    http.expectOne('/api/v1/role').flush([
      { id: 'r1', nazwa: 'Owner', opis: null, systemowa: true, uprawnienia: [], liczbaCzlonkow: 1 },
      {
        id: 'r2',
        nazwa: 'Accountant',
        opis: null,
        systemowa: true,
        uprawnienia: [],
        liczbaCzlonkow: 0,
      },
    ]);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Biuro X');
    expect(el.textContent).toContain('Accountant');
    const zatwierdz = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Zatwierdź'),
    );
    expect(zatwierdz?.textContent).not.toContain('Owner');
    zatwierdz?.click();
    const req = http.expectOne('/api/v1/dostep-biura/powiazania/p1/zatwierdz');
    expect(req.request.body).toEqual({ rolaIds: ['r2'] });
  });
});
