import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { SprawdzenieKsef, ZakupZKsef } from './ksef-model';
import { SprawdzenieKsefPanel } from './sprawdzenie-ksef';
import { WczytajZKsef } from './wczytaj-z-ksef';

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

describe('SprawdzenieKsefPanel', () => {
  const ADRES = '/api/v1/faktury/f1/ksef';

  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(SprawdzenieKsefPanel);
    fixture.componentRef.setInput('adres', ADRES);
    fixture.detectChanges();
    return {
      fixture,
      http: TestBed.inject(HttpTestingController),
      el: fixture.nativeElement as HTMLElement,
    };
  }

  const GOTOWA: SprawdzenieKsef = {
    struktura: 'FA (3)',
    gotowa: true,
    problemy: [],
    bledyPliku: [],
    obowiazek: { progSprzedazyRoku: null, rokProgu: null, progSprzedazyMiesiaca: '10000' },
  };

  it('pokazuje gotową fakturę i próg sprzedaży poza KSeF', async () => {
    const { fixture, http, el } = utworz();
    http.expectOne(ADRES).flush(GOTOWA);
    await ustal(fixture);
    expect(el.textContent).toContain('spełniają wymogi struktury');
    expect(el.textContent).toContain('10000 zł');
    expect(el.querySelector('.blad')).toBeNull();
    let zamknieto = false;
    fixture.componentInstance.zamknij.subscribe(() => (zamknieto = true));
    el.querySelector('button')!.click();
    expect(zamknieto).toBe(true);
  });

  it('pokazuje braki i błędy pliku, a błąd serwera jako alert', async () => {
    const { fixture, http, el } = utworz();
    http.expectOne(ADRES).flush({
      ...GOTOWA,
      gotowa: false,
      problemy: [
        { kod: 'nabywca_nip', komunikat: 'Brak NIP nabywcy', blokuje: true },
        { kod: 'szkic', komunikat: 'To szkic', blokuje: false },
      ],
      bledyPliku: [{ kod: 'schemat', komunikat: 'Zła data', linia: 3, pozycja: 1, element: 'P_1' }],
      obowiazek: { progSprzedazyRoku: '200000000', rokProgu: 2024, progSprzedazyMiesiaca: null },
    });
    await ustal(fixture);
    const bledy = [...el.querySelectorAll('li.blad')].map((x) =>
      x.textContent!.replace(/\s+/g, ' ').trim(),
    );
    expect(bledy).toEqual(['Brak NIP nabywcy', 'Zła data (P_1)']);
    expect(el.textContent).toContain('2024');

    fixture.componentRef.setInput('adres', '/api/v1/faktury/f2/ksef');
    fixture.detectChanges();
    http
      .expectOne('/api/v1/faktury/f2/ksef')
      .flush({ title: 'Nie znaleziono' }, { status: 404, statusText: 'Not Found' });
    await ustal(fixture);
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Nie znaleziono');
  });
});

describe('WczytajZKsef', () => {
  function utworz() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(WczytajZKsef);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const wybierz = (plik: File) => {
      const pole = el.querySelector<HTMLInputElement>('[data-testid=plik-ksef]')!;
      Object.defineProperty(pole, 'files', { value: [plik], configurable: true });
      pole.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    };
    return { fixture, el, wybierz, http: TestBed.inject(HttpTestingController) };
  }

  const WYNIK: ZakupZKsef = {
    struktura: 'FA (3)',
    typ: 'FZ',
    dane: { numerObcy: 'FV/1', pozycje: [] },
    bruttoFaktury: '123.00',
    uwagi: [{ kod: 'inny_nabywca', komunikat: 'Inny nabywca' }],
    bledyPliku: [
      { kod: 'bom', komunikat: 'Plik ma BOM', linia: null, pozycja: null, element: null },
    ],
  };

  it('wysyła numer przed plikiem i przekazuje odczytane dane', async () => {
    const { fixture, el, wybierz, http } = utworz();
    const przycisk = el.querySelector('button')!;
    expect(przycisk.disabled).toBe(true);
    const numer = el.querySelector<HTMLInputElement>('[data-testid=numer-ksef]')!;
    numer.value = ' N-1 ';
    numer.dispatchEvent(new Event('input'));
    wybierz(new File(['<a/>'], 'f.xml'));
    const odczytane: ZakupZKsef[] = [];
    fixture.componentInstance.wczytano.subscribe((w) => odczytane.push(w));
    przycisk.click();
    const zadanie = http.expectOne('/api/v1/zakupy/ksef/odczyt');
    const body = zadanie.request.body as FormData;
    expect([...body.keys()]).toEqual(['numerKsef', 'plik']);
    expect(body.get('numerKsef')).toBe('N-1');
    zadanie.flush(WYNIK);
    await ustal(fixture);
    expect(odczytane).toEqual([WYNIK]);
    expect(el.textContent).toContain('123.00');
    expect(el.textContent).toContain('Inny nabywca');
    expect(el.textContent).toContain('Plik ma BOM');
  });

  it('pokazuje powód odrzucenia pliku', async () => {
    const { fixture, el, wybierz, http } = utworz();
    wybierz(new File(['x'], 'f.xml'));
    el.querySelector('button')!.click();
    http
      .expectOne('/api/v1/zakupy/ksef/odczyt')
      .flush(
        { title: 'Błąd walidacji', errors: { plik: ['To nie jest plik XML faktury z KSeF.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await ustal(fixture);
    expect(el.textContent).toContain('To nie jest plik XML faktury z KSeF.');
    expect(el.querySelector('button')!.disabled).toBe(false);
  });
});
