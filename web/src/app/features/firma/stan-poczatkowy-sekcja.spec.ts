import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { StanPoczatkowy } from '../../core/firma/firma.service';
import { StanPoczatkowySekcja } from './stan-poczatkowy-sekcja';

const stan = (status: 'Roboczy' | 'Zatwierdzony'): StanPoczatkowy => ({
  rok: 2026,
  status,
  liczbaKorekt: 0,
  ostatniaKorektaPowod: null,
  wartosci: {
    przychodNarastajaco: '1000.50',
    kosztyNarastajaco: '200',
    remanentPoczatkowy: '0',
    zaliczkiPitZaplacone: '0',
    nadwyzkaVatDoPrzeniesienia: '0',
    skladkiSpoleczneZaplacone: '0',
    skladkiZdrowotneZaplacone: '0',
    straty: [{ rok: 2024, kwota: '500.00', odliczono: '0' }],
    uwagi: null,
  },
});

async function tick(f: { detectChanges(): void }) {
  await new Promise((r) => setTimeout(r));
  f.detectChanges();
}

describe('StanPoczatkowySekcja', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function utworz(odp: StanPoczatkowy | null) {
    const f = TestBed.createComponent(StanPoczatkowySekcja);
    f.detectChanges();
    const req = http.expectOne((r) => r.url === '/api/v1/firma/stan-poczatkowy');
    if (odp) {
      req.flush(odp);
    } else {
      req.flush({}, { status: 404, statusText: 'NF' });
    }
    await tick(f);
    f.detectChanges();
    return f;
  }

  it('brak stanu: komunikat i brak przycisku zatwierdzenia', async () => {
    const f = await utworz(null);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Brak stanu początkowego');
    expect(el.textContent).not.toContain('Zatwierdź');
  });

  it('roboczy: wypełnia formularz, wysyła kwoty jako tekst i pozwala zatwierdzić', async () => {
    const f = await utworz(stan('Roboczy'));
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Roboczy');
    expect(el.textContent).toContain('Zatwierdź');
    const przychod = el.querySelector<HTMLInputElement>('input[inputmode="decimal"]')!;
    expect(przychod.value).toBe('1000.50');
    przychod.value = '1 234,5';
    przychod.dispatchEvent(new Event('input'));
    el.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await tick(f);
    f.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Popraw dane');

    przychod.value = '1234,5';
    przychod.dispatchEvent(new Event('input'));
    el.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await Promise.resolve();
    const put = http.expectOne('/api/v1/firma/stan-poczatkowy');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body.rok).toBe(2026);
    expect(put.request.body.wartosci.przychodNarastajaco).toBe('1234.5');
    expect(put.request.body.wartosci.straty).toEqual([
      { rok: 2024, kwota: '500.00', odliczono: '0' },
    ]);
    put.flush(stan('Roboczy'));
    await tick(f);
  });

  it('zatwierdzony: wymaga powodu korekty', async () => {
    const f = await utworz(stan('Zatwierdzony'));
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).not.toContain('Zapisz roboczo');
    const przycisk = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Zapisz korektę'),
    )!;
    przycisk.click();
    await tick(f);
    f.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('powód korekty');

    const powod = Array.from(el.querySelectorAll('mat-form-field'))
      .find((m) => m.textContent?.includes('Powód korekty'))!
      .querySelector('input')!;
    powod.value = 'pomyłka w remanencie';
    powod.dispatchEvent(new Event('input'));
    przycisk.click();
    await Promise.resolve();
    const post = http.expectOne('/api/v1/firma/stan-poczatkowy/korekta');
    expect(post.request.body.powod).toBe('pomyłka w remanencie');
    post.flush(stan('Zatwierdzony'));
    await tick(f);
  });

  it('wczytaj rok: pobiera stan wskazanego roku, a przy 404 czyści formularz', async () => {
    const f = await utworz(stan('Roboczy'));
    const el = f.nativeElement as HTMLElement;
    const komp = f.componentInstance as unknown as {
      form: {
        patchValue(v: Record<string, unknown>): void;
        getRawValue(): Record<string, unknown>;
      };
    };
    komp.form.patchValue({ rok: 2025 });
    const przycisk = Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Wczytaj rok'),
    )!;
    przycisk.click();
    const req = http.expectOne((r) => r.url === '/api/v1/firma/stan-poczatkowy');
    expect(req.request.params.get('rok')).toBe('2025');
    req.flush({}, { status: 404, statusText: 'NF' });
    await tick(f);
    const w = komp.form.getRawValue();
    expect(w['rok']).toBe(2025);
    expect(w['przychodNarastajaco']).toBe('0');
    expect(el.textContent).toContain('Brak stanu początkowego');
  });
});
