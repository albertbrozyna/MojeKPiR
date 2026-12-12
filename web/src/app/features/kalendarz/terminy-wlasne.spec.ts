import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TerminyWlasne, parsujDni } from './terminy-wlasne';

const TERMIN = {
  id: 't1',
  tytul: 'Rata',
  opis: null,
  data: '2026-03-10',
  czestotliwosc: 'Miesiecznie',
  interwal: 1,
  powtarzajDo: null,
  liczbaWystapien: null,
  przesuniecie: 'Nastepny',
  przypomnijDniWczesniej: [7, 1],
  adresatUserId: null,
  aktywny: true,
  ukonczony: false,
  utworzonoO: '2026-01-01T00:00:00Z',
};
const JEDNORAZOWY = { ...TERMIN, id: 't2', tytul: 'Raz', czestotliwosc: 'Brak' };

describe('parsujDni', () => {
  it('parsuje listę dni rozdzieloną przecinkami i spacjami, pomijając nieliczbowe wpisy', () => {
    expect(parsujDni('7, 1')).toEqual([7, 1]);
    expect(parsujDni('30 7;1')).toEqual([30, 7, 1]);
    expect(parsujDni('')).toEqual([]);
    expect(parsujDni('a, 2.5, 3')).toEqual([3]);
  });
});

describe('Terminy własne', () => {
  async function start(lista: unknown[] = []) {
    TestBed.configureTestingModule({
      imports: [TerminyWlasne],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(TerminyWlasne);
    fixture.detectChanges();
    http.expectOne('/api/v1/kalendarz/terminy').flush(lista);
    await fixture.whenStable();
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  function wpisz(el: HTMLElement, nazwa: string, wartosc: string) {
    const input = el.querySelector(`input[formcontrolname="${nazwa}"]`) as HTMLInputElement;
    input.value = wartosc;
    input.dispatchEvent(new Event('input'));
  }

  function przycisk(el: HTMLElement, tekst: string) {
    return Array.from(el.querySelectorAll('button')).find((b) =>
      b.textContent?.includes(tekst),
    ) as HTMLButtonElement;
  }

  it('pokazuje listę i ukrywa „Wykonany” dla terminu cyklicznego', async () => {
    const { el } = await start([TERMIN, JEDNORAZOWY]);
    const wiersze = el.querySelectorAll('[data-testid="termin"]');
    expect(wiersze.length).toBe(2);
    expect(wiersze[0]?.textContent).not.toContain('Wykonany');
    expect(wiersze[1]?.textContent).toContain('Wykonany');
  });

  it('nie wysyła formularza bez tytułu i daty', async () => {
    const { el, http, fixture } = await start();
    przycisk(el, 'Zapisz').click();
    await fixture.whenStable();
    http.expectNone('/api/v1/kalendarz/terminy');
    expect(przycisk(el, 'Zapisz').disabled).toBe(true);
  });

  it('tworzy termin jednorazowy z przypomnieniami z pola tekstowego', async () => {
    const { el, http, fixture } = await start();
    wpisz(el, 'tytul', '  Złożyć dokument ');
    wpisz(el, 'data', '2026-04-15');
    fixture.detectChanges();
    przycisk(el, 'Zapisz').click();
    await fixture.whenStable();

    const post = http.expectOne('/api/v1/kalendarz/terminy');
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual({
      tytul: 'Złożyć dokument',
      data: '2026-04-15',
      czestotliwosc: 'Brak',
      interwal: 1,
      powtarzajDo: null,
      przesuniecie: 'Brak',
      przypomnijDniWczesniej: [7, 1],
      aktywny: true,
    });
    post.flush(JEDNORAZOWY);
    await fixture.whenStable();
    http.expectOne('/api/v1/kalendarz/terminy').flush([JEDNORAZOWY]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="termin"]').length).toBe(1);
  });

  it('edytuje termin przez PUT, a „Wykonany” wysyła POST ukoncz', async () => {
    const { el, http, fixture } = await start([TERMIN, JEDNORAZOWY]);
    przycisk(el, 'Edytuj').click();
    fixture.detectChanges();
    wpisz(el, 'tytul', 'Rata zmieniona');
    fixture.detectChanges();
    przycisk(el, 'Zapisz').click();
    await fixture.whenStable();
    const put = http.expectOne('/api/v1/kalendarz/terminy/t1');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body.tytul).toBe('Rata zmieniona');
    expect(put.request.body.czestotliwosc).toBe('Miesiecznie');
    expect(put.request.body.przesuniecie).toBe('Nastepny');
    put.flush(TERMIN);
    await fixture.whenStable();
    http.expectOne('/api/v1/kalendarz/terminy').flush([TERMIN, JEDNORAZOWY]);
    await fixture.whenStable();
    fixture.detectChanges();

    przycisk(el, 'Wykonany').click();
    await fixture.whenStable();
    const post = http.expectOne('/api/v1/kalendarz/terminy/t2/ukoncz');
    expect(post.request.method).toBe('POST');
    post.flush({ ...JEDNORAZOWY, ukonczony: true });
    await fixture.whenStable();
    http
      .expectOne('/api/v1/kalendarz/terminy')
      .flush([TERMIN, { ...JEDNORAZOWY, ukonczony: true }]);
    await fixture.whenStable();
    http.verify();
  });
});
