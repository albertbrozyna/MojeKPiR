import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { RaportZgodnosciEkran } from './raport-zgodnosci';
import { RaportZgodnosci, etykietaStatusuRaportu, wToku } from './raport-zgodnosci.service';

const URL = '/api/v1/raport-zgodnosci';

const RAPORT: RaportZgodnosci = {
  id: 'r1',
  od: '2026-01-01',
  do: '2026-12-31',
  sekcje: ['ksiega'],
  status: 'Gotowy',
  blad: null,
  kompletny: true,
  nazwaPliku: 'raport.zip',
  rozmiar: 2048,
  sha256: 'abc',
  manifestSha256: 'def',
  hashGlowyAudytu: null,
  lancuchAudytuPoprawny: true,
  liczbaPlikow: 7,
  utworzonoO: '2026-12-31T10:00:00Z',
  zakonczonoO: '2026-12-31T10:01:00Z',
  wygasaO: null,
};

describe('raport zgodności', () => {
  let http: HttpTestingController;

  function start() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(RaportZgodnosciEkran);
    fixture.detectChanges();
    return fixture;
  }

  async function zaladuj(fixture: ReturnType<typeof start>, raporty: RaportZgodnosci[]) {
    await Promise.resolve();
    http.expectOne(`${URL}/sekcje`).flush([
      { kod: 'ksiega', nazwa: 'Księga', wymaganeUprawnienie: null, dostepna: true },
      { kod: 'zus', nazwa: 'ZUS', wymaganeUprawnienie: 'zus.przegladaj', dostepna: false },
    ]);
    await fixture.whenStable();
    http.expectOne(`${URL}?limit=20`).flush(raporty);
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('etykiety i wykrywanie zleceń w toku', () => {
    expect(etykietaStatusuRaportu('Gotowy')).toBe('Gotowy');
    expect(etykietaStatusuRaportu('xyz')).toBe('xyz');
    expect(wToku({ status: 'WToku' })).toBe(true);
    expect(wToku({ status: 'Gotowy' })).toBe(false);
  });

  it('pokazuje listę raportów i zaznacza tylko dostępne sekcje', async () => {
    const fixture = start();
    await zaladuj(fixture, [RAPORT]);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="raport-r1"]')?.textContent).toContain('7');
    const pola = el.querySelectorAll('mat-checkbox');
    expect(pola.length).toBe(2);
    http.verify();
  });

  it('zleca raport z kluczem idempotencji i wybranymi sekcjami', async () => {
    const fixture = start();
    await zaladuj(fixture, []);
    const komp = fixture.componentInstance as unknown as {
      od: string;
      doDnia: string;
      zlec(): Promise<void>;
    };
    komp.od = '2026-01-01';
    komp.doDnia = '2026-12-31';
    const p = komp.zlec();
    const req = http.expectOne((r) => r.method === 'POST' && r.url === URL);
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(req.request.body).toEqual({ od: '2026-01-01', do: '2026-12-31', sekcje: ['ksiega'] });
    req.flush({ ...RAPORT, status: 'Oczekuje' });
    await Promise.resolve();
    http.expectOne(`${URL}?limit=20`).flush([{ ...RAPORT, status: 'Oczekuje' }]);
    await p;
    http.verify();
    fixture.destroy();
  });

  it('pobiera plik przez PlikiZSerwera', async () => {
    const fixture = start();
    const pobierz = vi.spyOn(TestBed.inject(PlikiZSerwera), 'pobierz').mockResolvedValue();
    await zaladuj(fixture, [RAPORT]);
    const komp = fixture.componentInstance as unknown as {
      pobierz(r: RaportZgodnosci): Promise<void>;
    };
    await komp.pobierz(RAPORT);
    expect(pobierz).toHaveBeenCalledWith(`${URL}/r1/plik`, 'raport.zip');
  });

  it('pokazuje błąd serwera przy weryfikacji zapisu', async () => {
    const fixture = start();
    await zaladuj(fixture, [RAPORT]);
    const komp = fixture.componentInstance as unknown as {
      weryfikujZapis(r: RaportZgodnosci): Promise<void>;
    };
    const p = komp.weryfikujZapis(RAPORT);
    http
      .expectOne(`${URL}/r1/weryfikacja`)
      .flush(
        { title: 'Raport nie istnieje.', code: 'raport_zgodnosci.nie_istnieje' },
        { status: 404, statusText: 'Not Found' },
      );
    await p;
    fixture.detectChanges();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[data-testid="blad"]')?.textContent,
    ).toContain('nie istnieje');
  });
});
