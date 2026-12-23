import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { UstawieniaWydrukow, Wydruki, pozycjeListy, przesunKod } from './wydruki';

const URL = '/api/v1/firma/wydruki';
const el = (kod: string, wymagany = false) => ({ kod, etykieta: `E-${kod}`, wymagany });

const USTAWIENIA: UstawieniaWydrukow = {
  wersja: 2,
  zmienionoO: '2026-12-20T10:00:00Z',
  jezyk: 'pl',
  kolor: '#1F3A5F',
  logoZalacznikId: 'logo-1',
  stopka: 'Stopka',
  sekcje: ['naglowek', 'pozycje', 'uwagi'],
  kolumny: ['nazwa'],
  polaWlasne: [],
  emailTemat: null,
  emailTresc: null,
  dostepneSekcje: [el('naglowek', true), el('pozycje', true), el('platnosc'), el('uwagi')],
  dostepneKolumny: [el('nazwa', true), el('pkwiu')],
  dostepnePolaWlasne: [],
};

const pole = (name: string, editable: boolean) => ({
  name,
  type: 'text',
  label: name,
  order: 1,
  section: null,
  required: false,
  minLength: null,
  maxLength: null,
  min: null,
  max: null,
  pattern: null,
  options: null,
  lookupSource: null,
  visible: true,
  editable,
  visibleWhen: null,
  requiredWhen: null,
});

/** Koniec operacji = przyciski znów aktywne. */
async function gotowe(fixture: { detectChanges(): void; nativeElement: HTMLElement }) {
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.przyciski button:not([disabled])')).toBeTruthy();
  });
}

describe('Wydruki', () => {
  async function utworz(editable = true) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Wydruki);
    http.expectOne(URL).flush(USTAWIENIA);
    await fixture.whenStable();
    (await vi.waitFor(() => http.expectOne(`${URL}/metadane-formularza`))).flush({
      pola: [pole('stopka', editable), pole('kolor', editable)],
      uklad: null,
    });
    await fixture.whenStable();
    (await vi.waitFor(() => http.expectOne(`${URL}/wersje`))).flush([
      USTAWIENIA,
      { ...USTAWIENIA, wersja: 1 },
    ]);
    await gotowe(fixture);
    return { fixture, http, el: fixture.nativeElement as HTMLElement };
  }

  const przycisk = (e: HTMLElement, tekst: string) =>
    [...e.querySelectorAll('button')].find((b) =>
      (b.textContent + (b.getAttribute('aria-label') ?? '')).includes(tekst),
    )!;

  it('kolejność list: wybrane w swojej kolejności, potem pominięte; przesunięcie nie wychodzi poza listę', () => {
    expect(
      pozycjeListy(USTAWIENIA.dostepneSekcje, ['uwagi', 'naglowek']).map((p) => p.kod),
    ).toEqual(['uwagi', 'naglowek', 'pozycje', 'platnosc']);
    expect(przesunKod(['a', 'b'], 'b', -1)).toEqual(['b', 'a']);
    expect(przesunKod(['a', 'b'], 'b', 1)).toEqual(['a', 'b']);
  });

  it('zapis wysyła pola, kolejność sekcji, logo i wersję, na której pracował użytkownik', async () => {
    const { fixture, http, el } = await utworz();
    const pola = [...el.querySelectorAll<HTMLInputElement>('fieldset ul input')];
    expect(pola[0]!.disabled).toBe(true);
    pola[3]!.click();
    fixture.detectChanges();
    przycisk(el, 'Wyżej: E-uwagi').click();
    fixture.detectChanges();
    przycisk(el, 'Zapisz').click();
    const zapis = http.expectOne((r) => r.method === 'PUT' && r.url === URL);
    expect(zapis.request.body).toMatchObject({
      sekcje: ['naglowek', 'uwagi', 'pozycje', 'platnosc'],
      kolumny: ['nazwa'],
      logoZalacznikId: 'logo-1',
      stopka: 'Stopka',
      wersja: 2,
    });
    zapis.flush({ ...USTAWIENIA, wersja: 3 });
    await fixture.whenStable();
    (await vi.waitFor(() => http.expectOne(`${URL}/wersje`))).flush([]);
    await gotowe(fixture);
    expect(el.textContent).toContain('Ustawienia zapisane.');
  });

  it('podgląd pobiera PDF niezapisanych ustawień, a błąd z treści binarnej trafia na ekran', async () => {
    const { fixture, http, el } = await utworz();
    const zapisz = vi
      .spyOn(TestBed.inject(PlikiZSerwera), 'zapisz')
      .mockImplementation(() => undefined);
    przycisk(el, 'Podgląd PDF').click();
    (await vi.waitFor(() => http.expectOne(`${URL}/podglad`))).flush(new Blob(['%PDF']), {
      headers: { 'Content-Disposition': 'attachment; filename="wzor.pdf"' },
    });
    await gotowe(fixture);
    expect(zapisz).toHaveBeenCalledWith(expect.any(Blob), 'wzor.pdf');

    przycisk(el, 'Podgląd PDF').click();
    (await vi.waitFor(() => http.expectOne(`${URL}/podglad`))).flush(
      new Blob([JSON.stringify({ title: 'Zły kolor', errors: {} })]),
      {
        status: 400,
        statusText: 'Bad Request',
      },
    );
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(el.querySelector('[role=alert]')?.textContent).toContain('Zły kolor');
    });
  });

  it('bez prawa edycji nie ma zapisu ani przywracania', async () => {
    const { el } = await utworz(false);
    expect(przycisk(el, 'Zapisz')).toBeUndefined();
    expect(przycisk(el, 'Przywróć')).toBeUndefined();
    expect(przycisk(el, 'Podgląd PDF')).toBeDefined();
  });
});
