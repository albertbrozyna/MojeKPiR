import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FakturaWysylka, etykietaStatusuWysylki } from './faktura-wysylka';

const BAZA = '/api/v1/faktury/f1';
const pole = (name: string) => ({
  name,
  type: 'text',
  label: name,
  order: 1,
  section: null,
  required: true,
  minLength: null,
  maxLength: null,
  min: null,
  max: null,
  pattern: null,
  options: null,
  lookupSource: null,
  visible: true,
  editable: true,
  visibleWhen: null,
  requiredWhen: null,
});

describe('FakturaWysylka', () => {
  it('podpowiada treść, wysyła z kluczem idempotencji i pokazuje historię z powodem błędu', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(FakturaWysylka);
    fixture.componentRef.setInput('fakturaId', 'f1');
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    (await vi.waitFor(() => http.expectOne(`${BAZA}/wysylki/propozycja`))).flush({
      adresy: 'k@example.com',
      temat: 'FV/1',
      tresc: 'Treść',
      jezyk: 'pl',
    });
    await fixture.whenStable();
    (await vi.waitFor(() => http.expectOne('/api/v1/faktury/wysylka/metadane-formularza'))).flush({
      pola: ['adresy', 'temat', 'tresc'].map(pole),
      uklad: null,
    });
    await fixture.whenStable();
    (await vi.waitFor(() => http.expectOne(`${BAZA}/wysylki`))).flush([]);
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(el.querySelector('button[mat-flat-button]:not([disabled])')).toBeTruthy();
    });

    [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Wyślij')!.click();
    const wyslij = await vi.waitFor(() => http.expectOne(`${BAZA}/wyslij-email`));
    expect(wyslij.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(wyslij.request.body).toMatchObject({ adresy: 'k@example.com', temat: 'FV/1' });
    wyslij.flush([]);
    await fixture.whenStable();
    (await vi.waitFor(() => http.expectOne(`${BAZA}/wysylki`))).flush([
      {
        id: '1',
        adres: 'k@example.com',
        temat: 'FV/1',
        jezyk: 'pl',
        status: 'Nieudana',
        zleconoO: '2026-12-20T10:00:00Z',
        zakonczonoO: null,
        blad: 'Serwer odmówił',
      },
    ]);
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(el.querySelector('button[mat-flat-button]:not([disabled])')).toBeTruthy();
    });
    expect(el.textContent).toContain('Wiadomość czeka na wysłanie');
    expect(el.textContent).toContain('nieudana');
    expect(el.textContent).toContain('Serwer odmówił');
    expect(etykietaStatusuWysylki('Oczekuje')).toBe('w kolejce');
    http.verify();
  });
});
