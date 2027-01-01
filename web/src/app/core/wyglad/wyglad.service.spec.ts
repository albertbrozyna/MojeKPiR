import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { WygladService } from './wyglad.service';

describe('WygladService', () => {
  const html = document.documentElement;

  const ustawModul = () =>
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

  beforeEach(() => {
    localStorage.clear();
    ustawModul();
  });
  afterEach(() => localStorage.clear());

  it('domyślnie bierze tryb z systemu i niczego nie zapisuje', () => {
    TestBed.inject(WygladService);
    expect(html.dataset['tryb']).toBe('systemowy');
    expect(html.dataset['paleta']).toBe('las');
    expect(localStorage.length).toBe(0);
  });

  it('zapamiętuje wybór', () => {
    void TestBed.inject(WygladService).ustaw({ tryb: 'ciemny', paleta: 'granat' });
    expect(html.dataset['tryb']).toBe('ciemny');

    TestBed.resetTestingModule();
    ustawModul();
    const nowy = TestBed.inject(WygladService);
    expect([nowy.tryb(), nowy.paleta()]).toEqual(['ciemny', 'granat']);
  });

  it('ignoruje uszkodzony albo nieznany zapis', () => {
    localStorage.setItem('mkp.wyglad', '{"tryb":"tęczowy","paleta":3}');
    expect(TestBed.inject(WygladService).tryb()).toBe('systemowy');
    TestBed.resetTestingModule();
    ustawModul();
    localStorage.setItem('mkp.wyglad', '{');
    expect(TestBed.inject(WygladService).paleta()).toBe('las');
  });

  async function zKontem(konto: object) {
    const usluga = TestBed.inject(WygladService);
    const http = TestBed.inject(HttpTestingController);
    const wczytanie = usluga.wczytaj();
    http.expectOne('/api/v1/wyglad').flush({
      tryb: null,
      paleta: null,
      paletaFirmy: null,
      mozeZmienicFirme: false,
      ...konto,
    });
    await wczytanie;
    return { usluga, http };
  }

  it('wybór z konta jest ważniejszy niż paleta firmy i zapis przeglądarki', async () => {
    localStorage.setItem('mkp.wyglad', '{"tryb":"jasny","paleta":"miedz"}');
    const { usluga } = await zKontem({ tryb: 'ciemny', paleta: 'sliwka', paletaFirmy: 'granat' });
    expect([usluga.tryb(), usluga.paleta(), usluga.jakWFirmie()]).toEqual([
      'ciemny',
      'sliwka',
      false,
    ]);
  });

  it('bez wyboru bierze paletę firmy, a nieznaną pomija', async () => {
    const { usluga, http } = await zKontem({ paleta: 'z-nowszej-wersji', paletaFirmy: 'granat' });
    expect([usluga.paleta(), usluga.jakWFirmie()]).toEqual(['granat', true]);

    // Zmiana trybu nie utrwala palety, więc użytkownik dalej widzi paletę firmy.
    const zapis = usluga.ustaw({ tryb: 'ciemny' });
    const put = http.expectOne('/api/v1/wyglad');
    expect(put.request.body).toEqual({ tryb: 'ciemny', paleta: 'z-nowszej-wersji' });
    put.flush(null);
    await zapis;
  });

  it('własna paleta i powrót do palety firmy', async () => {
    const { usluga, http } = await zKontem({ paletaFirmy: 'granat', mozeZmienicFirme: true });
    const wlasna = usluga.ustaw({ paleta: 'miedz' });
    http.expectOne('/api/v1/wyglad').flush(null, { status: 500, statusText: 'x' });
    await wlasna;
    expect([usluga.paleta(), usluga.jakWFirmie()]).toEqual(['miedz', false]);

    const powrot = usluga.ustaw({ paleta: null });
    const put = http.expectOne('/api/v1/wyglad');
    expect(put.request.body).toEqual({ tryb: null, paleta: null });
    put.flush(null);
    await powrot;
    expect(usluga.paleta()).toBe('granat');

    const firma = usluga.ustawFirme('las');
    http.expectOne('/api/v1/wyglad/firma').flush(null);
    expect(await firma).toBe(true);
    expect(usluga.paletaFirmy()).toBe('las');
    const blad = usluga.ustawFirme(null);
    http.expectOne('/api/v1/wyglad/firma').flush(null, { status: 403, statusText: 'x' });
    expect(await blad).toBe(false);
  });

  it('błąd wczytania zostawia wygląd z przeglądarki', async () => {
    localStorage.setItem('mkp.wyglad', '{"tryb":"jasny","paleta":"miedz"}');
    const usluga = TestBed.inject(WygladService);
    const wczytanie = usluga.wczytaj();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/wyglad')
      .flush(null, { status: 503, statusText: 'x' });
    await wczytanie;
    expect([usluga.paleta(), usluga.mozeZmienicFirme()]).toEqual(['miedz', false]);
  });
});
