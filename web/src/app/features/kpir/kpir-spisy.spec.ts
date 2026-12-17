import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirRok, ostrzezeniaDochodu } from './kpir-rok';
import { KpirSpisy } from './kpir-spisy';

const tick = () => new Promise<void>((r) => setTimeout(r));

describe('KpirSpisy', () => {
  it('lista z metadanych (z edytorem układu) i dane roku jako zwykła tablica', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirSpisy);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/spisy/metadane-listy').flush({
      columns: [
        {
          name: 'dataSpisu',
          label: 'Data spisu',
          type: 'date',
          order: 1,
          sortable: false,
          sortKey: null,
          format: null,
        },
        {
          name: 'wartoscSpisu',
          label: 'Wartość',
          type: 'money',
          order: 2,
          sortable: false,
          sortKey: null,
          format: null,
        },
      ],
      filters: [{ name: 'rok', label: 'Rok', type: 'decimal', options: null }],
      sorts: [],
    });
    await tick();
    const req = http.expectOne((r) => r.url === '/api/v1/kpir/spisy');
    expect(req.request.params.get('rok')).toBe(String(new Date().getFullYear()));
    req.flush([{ id: 's1', dataSpisu: '2026-12-31', wartoscSpisu: '123.45' }]);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Dostosuj widok');
    expect(el.textContent).toContain('Wartość');
    expect(el.querySelector('td a')?.getAttribute('href')).toBe('/kpir/spisy/s1');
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
