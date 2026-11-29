import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { UlgiSekcja } from './ulgi-sekcja';

async function stabilnie(f: { whenStable(): Promise<unknown>; detectChanges(): void }) {
  await f.whenStable();
  f.detectChanges();
}

describe('UlgiSekcja', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pokazuje listę ulg i dodaje nową', async () => {
    const f = TestBed.createComponent(UlgiSekcja);
    f.detectChanges();
    http
      .expectOne('/api/v1/firma/ulgi')
      .flush([
        { id: 'u1', rodzaj: 'UlgaNaStart', nazwa: 'Ulga na start', od: '2026-01-01', do: null },
      ]);
    await stabilnie(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Ulga na start');
    expect(el.textContent).toContain('bezterminowo');

    const inputs = Array.from(
      el.querySelectorAll<HTMLInputElement>('form:nth-of-type(2) input'),
    ) as [HTMLInputElement, HTMLInputElement];
    inputs[0].value = 'MalyZusPlus';
    inputs[0].dispatchEvent(new Event('input'));
    inputs[1].value = '2026-02-01';
    inputs[1].dispatchEvent(new Event('input'));
    el.querySelector<HTMLFormElement>('form:nth-of-type(2)')!.dispatchEvent(new Event('submit'));
    await Promise.resolve();
    const post = http.expectOne('/api/v1/firma/ulgi');
    expect(post.request.body).toEqual({ rodzaj: 'MalyZusPlus', od: '2026-02-01', do: null });
    post.flush({});
    await stabilnie(f);
    http.expectOne('/api/v1/firma/ulgi').flush([]);
    await stabilnie(f);
  });

  it('bez daty zakończenia nie wysyła żądania', async () => {
    const f = TestBed.createComponent(UlgiSekcja);
    f.detectChanges();
    http
      .expectOne('/api/v1/firma/ulgi')
      .flush([{ id: 'u1', rodzaj: 'X', nazwa: 'X', od: '2026-01-01', do: null }]);
    await stabilnie(f);
    const el = f.nativeElement as HTMLElement;
    el.querySelector<HTMLButtonElement>('li button')!.click();
    await stabilnie(f);
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('datę zakończenia');
  });
});
