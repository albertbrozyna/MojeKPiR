import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirRok, ostrzezeniaDochodu } from './kpir-rok';
import { KpirSpisy } from './kpir-spisy';

const tick = () => new Promise<void>((r) => setTimeout(r));

describe('KpirSpisy', () => {
  it('ładuje listę spisów roku i pokazuje wartość oraz status', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirSpisy);
    fixture.detectChanges();
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/spisy')
      .flush([
        {
          id: 's1',
          przyczyna: 'koniec_roku',
          przyczynaEtykieta: 'Na koniec roku podatkowego',
          dataSpisu: '2026-12-31',
          status: 'Zatwierdzony',
          liczbaPozycji: 2,
          wartoscSpisu: '123.45',
          wpisKpirId: null,
        },
      ]);
    await tick();
    fixture.detectChanges();
    const tekst = (fixture.nativeElement as HTMLElement).textContent;
    expect(tekst).toContain('123.45');
    expect(tekst).toContain('Zatwierdzony');
  });
});

describe('KpirRok', () => {
  it('ostrzeżenia o braku spisów', () => {
    expect(
      ostrzezeniaDochodu({ brakSpisuPoczatkowego: true, brakSpisuKoncowego: true } as never),
    ).toHaveLength(2);
    expect(
      ostrzezeniaDochodu({ brakSpisuPoczatkowego: false, brakSpisuKoncowego: false } as never),
    ).toHaveLength(0);
  });

  it('zamknięcie roku wymaga potwierdzenia i wysyła flagę bez spisu', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirRok);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    (fixture.componentInstance as unknown as { bezSpisu: boolean }).bezSpisu = true;
    Array.from(el.querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Zamknij rok'))!
      .click();
    await tick();
    const r = http.expectOne((x) => x.url.endsWith('/zamknij'));
    expect(r.request.body.bezSpisu).toBe(true);
    r.flush({
      rok: 2026,
      okresy: [{ rok: 2026, miesiac: 1, status: 'Zamkniety' }],
      dochod: {
        dochod: '10.00',
        remanentPoczatkowy: { wartosc: '0' },
        remanentKoncowy: { wartosc: '0' },
      },
    });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('10.00');
    expect(el.textContent).toContain('2026-01');
  });
});
