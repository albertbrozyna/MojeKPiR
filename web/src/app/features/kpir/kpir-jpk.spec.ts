import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  FormularzJpk,
  KpirJpk,
  bledyFormularzaJpk,
  etykietaStatusuJpk,
  zlecenieZFormularza,
} from './kpir-jpk';

const tick = () => new Promise<void>((r) => setTimeout(r));

const baza = (): FormularzJpk => ({
  cel: 1,
  rok: 2026,
  zakresDat: false,
  dataOd: '',
  dataDo: '',
  imie: '',
  nazwisko: '',
  dataUrodzenia: '',
  kodUrzedu: '',
  kasowyPit: false,
  natura: '',
});

const plik = (id: string, status: string) => ({
  id,
  rodzaj: 'JPK_PKPIR',
  kodSystemowy: 'JPK_PKPIR (3)',
  celZlozenia: 1,
  dataOd: '2026-01-01',
  dataDo: '2026-12-31',
  rok: 2026,
  status,
  sha256: 'x',
  rozmiarBajtow: 10,
  liczbaWierszy: 3,
  sumaPrzychodow: '100.00',
  ostrzezenia: ['Uzupełniono pole „Nie dotyczy”'],
  wygenerowanoO: '2027-01-02T00:00:00Z',
  zatwierdzonoO: null,
  wyslanoO: null,
  dataWyslania: null,
  numerReferencyjny: null,
  zastapionoO: null,
});

describe('JPK_PKPIR — logika formularza', () => {
  it('zlecenie roczne: rok, bez zakresu, podatnik pominięty gdy pusty', () => {
    const z = zlecenieZFormularza({ ...baza(), dataOd: '2026-01-01', zakresDat: true });
    expect(z).toMatchObject({ celZlozenia: 1, rok: 2026, dataOd: null, podatnik: null });
  });

  it('zlecenie na żądanie z zakresem dat i danymi podatnika', () => {
    const z = zlecenieZFormularza({
      ...baza(),
      cel: 0,
      zakresDat: true,
      dataOd: '2026-01-01',
      dataDo: '2026-03-31',
      nazwisko: ' Kowalski ',
      kodUrzedu: '1234',
      natura: '5,5',
    });
    expect(z.rok).toBeNull();
    expect(z.dataDo).toBe('2026-03-31');
    expect(z.podatnik?.nazwisko).toBe('Kowalski');
    expect(z.wynagrodzeniaWNaturze).toBe('5.5');
  });

  it('walidacja: zakres w jednym roku, kod urzędu, liczba', () => {
    expect(bledyFormularzaJpk(baza())).toHaveLength(0);
    expect(
      bledyFormularzaJpk({
        ...baza(),
        cel: 0,
        zakresDat: true,
        dataOd: '2026-05-01',
        dataDo: '2026-04-01',
      }),
    ).toHaveLength(1);
    expect(
      bledyFormularzaJpk({
        ...baza(),
        cel: 0,
        zakresDat: true,
        dataOd: '2025-12-01',
        dataDo: '2026-01-31',
      }),
    ).toHaveLength(1);
    expect(bledyFormularzaJpk({ ...baza(), kodUrzedu: '12a', natura: 'x' })).toHaveLength(2);
  });

  it('etykiety statusów', () => {
    expect(etykietaStatusuJpk('Wyslany')).toBe('Wysłany');
  });
});

describe('KpirJpk (ekran)', () => {
  async function start(pliki: unknown[]) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KpirJpk);
    fixture.detectChanges();
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/jpk').flush(pliki);
    await tick();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  const przycisk = (el: HTMLElement, tekst: string) =>
    Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes(tekst));

  it('operacje zależą od statusu, pokazuje ostrzeżenia i zatwierdza', async () => {
    const { http, fixture, el } = await start([plik('a', 'Wygenerowany')]);
    expect(el.textContent).toContain('Nie dotyczy');
    expect(przycisk(el, 'Zatwierdź')).toBeDefined();
    expect(przycisk(el, 'Oznacz jako wysłany…')).toBeUndefined();

    przycisk(el, 'Zatwierdź')!.click();
    await tick();
    http.expectOne('/api/v1/kpir/jpk/a/zatwierdz').flush(plik('a', 'Zatwierdzony'));
    await tick();
    http.expectOne((r) => r.url === '/api/v1/kpir/jpk').flush([plik('a', 'Zatwierdzony')]);
    await tick();
    fixture.detectChanges();
    expect(przycisk(el, 'Oznacz jako wysłany…')).toBeDefined();
    expect(przycisk(el, 'Zatwierdź')).toBeUndefined();
  });

  it('walidacja XSD pokazuje błędy schematu', async () => {
    const { http, fixture, el } = await start([plik('a', 'Wygenerowany')]);
    przycisk(el, 'Waliduj XSD')!.click();
    await tick();
    http.expectOne('/api/v1/kpir/jpk/a/walidacja').flush({
      id: 'a',
      poprawny: false,
      skrotZgodny: true,
      bledy: [{ linia: 3, pozycja: 7, wiersz: null, komunikat: 'Brak elementu K_1' }],
    });
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('3:7');
    expect(el.textContent).toContain('Brak elementu K_1');
  });
});
