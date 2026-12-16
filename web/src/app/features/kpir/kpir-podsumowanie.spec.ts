import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { KpirPodsumowanie } from './kpir-podsumowanie';

const tick = () => new Promise<void>((r) => setTimeout(r));

describe('KpirPodsumowanie', () => {
  async function start(odp: () => void) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: 'kpir/podsumowanie/:okres', component: KpirPodsumowanie }]),
      ],
    });
    const harness = await RouterTestingHarness.create();
    void harness.navigateByUrl('/kpir/podsumowanie/2026-03', KpirPodsumowanie);
    await tick();
    odp();
    await tick();
    harness.fixture.detectChanges();
    return harness.fixture.nativeElement as HTMLElement;
  }

  it('pokazuje sumy miesięczne i narastające kolumn kwotowych', async () => {
    const http = () => TestBed.inject(HttpTestingController);
    const el = await start(() =>
      http()
        .expectOne(
          (r) => r.url === '/api/v1/kpir/podsumowanie' && r.params.get('okres') === '2026-03',
        )
        .flush({
          rok: 2026,
          miesiac: 3,
          wersjaWzoru: '2026',
          liczbaZapisow: 4,
          kolumny: [
            {
              kolumna: 9,
              kod: 'przychod_razem',
              etykieta: 'Razem przychód',
              sumowanie: 'Miesieczne',
              miesiac: '1500.50',
              narastajaco: '4000.00',
            },
          ],
        }),
    );
    expect(el.querySelector('h1')?.textContent).toContain('2026-03');
    expect(el.textContent).toContain('9. Razem przychód');
    expect(el.textContent).toContain('1 500,50');
    expect(el.textContent).toContain('4 000,00');
  });

  it('błąd serwera jest pokazany jako alert', async () => {
    const el = await start(() =>
      TestBed.inject(HttpTestingController)
        .expectOne((r) => r.url === '/api/v1/kpir/podsumowanie')
        .flush({ title: 'Okres w formacie RRRR-MM.' }, { status: 400, statusText: 'Bad Request' }),
    );
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('RRRR-MM');
  });
});
