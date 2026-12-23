import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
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

  const pole = (
    name: string,
    type: TypPola,
    label: string,
    order: number,
    editable: boolean,
  ): MetadanePola => ({
    name,
    type,
    label,
    order,
    editable,
    section: null,
    required: name === 'rok',
    minLength: null,
    maxLength: null,
    min: null,
    max: null,
    pattern: null,
    options: null,
    lookupSource: null,
    visible: true,
    visibleWhen: null,
    requiredWhen: null,
  });
  const POLA_ROKU = [
    pole('rok', 'integer', 'Rok', 10, true),
    pole('wynagrodzeniaWNaturze', 'money', 'Wynagrodzenia w naturze', 20, true),
    pole('bezSpisu', 'boolean', 'Bez spisu', 30, true),
  ];
  const POLA_DOCHODU = [
    pole('dochod', 'money', 'Dochód', 10, false),
    pole('remanentKoncowy.wartosc', 'money', 'Remanent końcowy', 20, false),
  ];

  async function utworzRok(polaRoku: unknown[]) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirRok);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/rok/metadane-zamkniecia').flush({ pola: polaRoku, uklad: null });
    http.expectOne('/api/v1/kpir/rok/metadane-dochodu').flush({ pola: POLA_DOCHODU, uklad: null });
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('formularz z metadanych z edytorem układu; obliczenie dochodu pokazuje wynik tylko do odczytu', async () => {
    const { http, fixture, el } = await utworzRok(POLA_ROKU);
    expect(el.textContent).toContain('Dostosuj widok');
    Array.from(el.querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Oblicz dochód'))!
      .click();
    await tick();
    const r = http.expectOne((x) => x.url.endsWith('/kpir/dochod'));
    expect(r.request.params.get('rok')).toBe(String(new Date().getFullYear()));
    r.flush({
      dochod: '123.45',
      remanentPoczatkowy: { wartosc: '0' },
      remanentKoncowy: { wartosc: '7.00' },
      brakSpisuPoczatkowego: true,
      brakSpisuKoncowego: false,
    });
    await tick();
    fixture.detectChanges();
    const wyniki = Array.from(el.querySelectorAll('input')).filter((i) => i.disabled);
    expect(wyniki.map((i) => i.value)).toEqual(expect.arrayContaining(['123.45', '7.00']));
    expect(el.textContent).toContain('remanent początkowy przyjęto jako 0');
  });

  it('bez prawa zamknięcia (pole „bez spisu” nieedytowalne) nie ma przycisku zamknięcia', async () => {
    const { el } = await utworzRok(
      POLA_ROKU.map((p) => (p.name === 'bezSpisu' ? { ...p, editable: false } : p)),
    );
    expect(
      Array.from(el.querySelectorAll('button')).some((b) => b.textContent?.includes('Zamknij rok')),
    ).toBe(false);
  });

  it('zamknięcie roku wymaga potwierdzenia i wysyła flagę bez spisu z formularza', async () => {
    const { http, fixture, el } = await utworzRok(POLA_ROKU);
    const bezSpisu = el.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    bezSpisu.click();
    fixture.detectChanges();
    Array.from(el.querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Zamknij rok'))!
      .click();
    await tick();
    expect(TestBed.inject(Potwierdzenie).zapytaj).toHaveBeenCalled();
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
    expect(el.textContent).toContain('2026-01');
    expect(el.textContent).toContain('Rok zamknięty.');
  });
});
