import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { poziomPewnosci } from '../../core/ocr/ocr.service';
import { Zalacznik } from '../../core/zalaczniki/zalaczniki.service';
import { OcrSzkic } from './ocr-szkic';

const zalacznik: Zalacznik = {
  id: 'z1',
  wlascicielTyp: 'kontrahent',
  wlascicielId: 'k1',
  nazwa: 'faktura.pdf',
  aktualnaWersja: 1,
  typTresci: 'application/pdf',
  rozmiar: 100,
  sha256: 'x',
  statusSkanu: 'Czysty',
  usuniety: false,
  retencjaDo: null,
  utworzonoO: '2026-01-01T00:00:00Z',
};

const pole = (
  wartosc: string | null,
  pewnosc: number,
  ekstraktor: string | null = 'reguly-pl',
) => ({
  wartosc,
  pewnosc,
  zrodlo: null,
  fragment: null,
  ekstraktor,
});

const zadanie = (status: string, extra: object = {}) => ({
  id: 'o1',
  zalacznikId: 'z1',
  numerWersji: 1,
  status,
  silnik: 'pdf-tekst',
  ekstraktory: 'reguly-pl',
  kodBledu: null,
  kontrahentId: null,
  utworzonoO: '2026-01-01T00:00:00Z',
  zakonczonoO: null,
  rozstrzygnietoO: null,
  wygasaO: '2026-02-01T00:00:00Z',
  ...extra,
});

describe('OcrSzkic', () => {
  let fixture: ComponentFixture<OcrSzkic>;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OcrSzkic);
    fixture.componentRef.setInput('zalacznik', zalacznik);
  });

  afterEach(() => http.verify());

  const tekst = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
  const tick = async () => {
    await fixture.whenStable();
    fixture.detectChanges();
  };

  it('pokazuje szkic z podświetleniem pewności i akceptuje poprawione pola', async () => {
    fixture.detectChanges();
    const zlec = http.expectOne('/api/v1/ocr/zadania');
    expect(zlec.request.method).toBe('POST');
    expect(zlec.request.body).toEqual({ zalacznikId: 'z1', wersja: 1 });
    zlec.flush(
      zadanie('Gotowe', {
        szkic: {
          wersja: 1,
          pola: { numerFaktury: pole('FV/1/2026', 0.95), sprzedawcaNip: pole('5260250274', 0.4) },
          ostrzezenia: ['ocr.suma_niezgodna'],
        },
      }),
    );
    await tick();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-pewnosc="wysoka"]')).toBeTruthy();
    expect(el.querySelector('[data-pewnosc="niska"]')).toBeTruthy();
    expect(tekst()).toContain('Netto + VAT nie zgadza się');

    const input = el.querySelector<HTMLInputElement>('.pole input')!;
    expect(input.value).toBe('FV/1/2026');

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const akc = http.expectOne('/api/v1/ocr/zadania/o1/akceptuj');
    expect(akc.request.body.pola.numerFaktury).toBe('FV/1/2026');
    expect(akc.request.body.kontrahent).toBeNull();
    akc.flush({ zadanie: zadanie('Zaakceptowane'), kontrahentId: null, kontrahentAkcja: null });
    await tick();
    expect(tekst()).toContain('Zaakceptowano.');
  });

  it('pokazuje komunikat błędu zadania', async () => {
    fixture.detectChanges();
    http
      .expectOne('/api/v1/ocr/zadania')
      .flush(zadanie('Blad', { kodBledu: 'ocr.brak_warstwy_tekstowej' }));
    await tick();
    expect(tekst()).toContain('nie ma warstwy tekstowej');
  });

  it('pokazuje brak uprawnień przy 403', async () => {
    fixture.detectChanges();
    http
      .expectOne('/api/v1/ocr/zadania')
      .flush({ status: 403 }, { status: 403, statusText: 'Forbidden' });
    await tick();
    expect(tekst()).toContain('Brak uprawnień');
  });
});

describe('poziomPewnosci', () => {
  it('klasyfikuje progi', () => {
    expect(poziomPewnosci(undefined)).toBe('brak');
    expect(poziomPewnosci(pole('x', 0.9))).toBe('wysoka');
    expect(poziomPewnosci(pole('x', 0.7))).toBe('srednia');
    expect(poziomPewnosci(pole('x', 0.3))).toBe('niska');
    expect(poziomPewnosci(pole('x', 1, 'reczne'))).toBe('reczna');
    expect(poziomPewnosci(pole(null, 0))).toBe('brak');
  });
});
