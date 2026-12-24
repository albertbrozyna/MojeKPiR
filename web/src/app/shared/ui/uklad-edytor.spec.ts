import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { UkladEdytor } from './uklad-edytor';

const KATALOG = [
  {
    klucz: 'nazwa',
    etykieta: 'Nazwa',
    typ: 'text',
    wymagane: true,
    moznaUkryc: false,
    sortowalne: false,
    wlasne: false,
  },
  {
    klucz: 'email',
    etykieta: 'E-mail',
    typ: 'text',
    wymagane: false,
    moznaUkryc: true,
    sortowalne: false,
    wlasne: false,
  },
  {
    klucz: 'telefon',
    etykieta: 'Telefon',
    typ: 'text',
    wymagane: false,
    moznaUkryc: true,
    sortowalne: false,
    wlasne: false,
  },
];

const tick = () => new Promise<void>((r) => setTimeout(r, 0));

async function start(
  rodzaj: 'formularz' | 'lista' = 'formularz',
  uprawnienia: string[] = ['uklady.preferencje'],
) {
  TestBed.configureTestingModule({
    imports: [UkladEdytor],
    providers: [provideHttpClient(), provideHttpClientTesting()],
  });
  const http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(UkladEdytor);
  fixture.componentRef.setInput(
    'zasob',
    rodzaj === 'lista' ? 'kontrahent.lista' : 'kontrahent.formularz',
  );
  fixture.detectChanges();
  http
    .expectOne((r) => r.url === '/api/v1/uklady/rozwiaz')
    .flush({ zasob: 'x', rodzaj, uklad: null, pola: KATALOG });
  http.expectOne('/api/v1/me/uprawnienia').flush(uprawnienia);
  await fixture.whenStable();
  await tick();
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  return { http, fixture, el };
}

function klawisz(el: HTMLElement, klucz: string, key: string, init: KeyboardEventInit = {}) {
  const cel = el.querySelector(`[data-klucz="${klucz}"]`) as HTMLElement;
  cel.dispatchEvent(
    new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init }),
  );
}

const kolejnosc = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('[data-klucz]')).map((e) => e.getAttribute('data-klucz'));
const komunikat = (el: HTMLElement) => el.querySelector('[aria-live="polite"]')?.textContent ?? '';

describe('UkladEdytor (formularz)', () => {
  it('renderuje pola jako fokusowalne elementy z opisem dostępności i regionem aria-live', async () => {
    const { el } = await start();
    expect(kolejnosc(el)).toEqual(['nazwa', 'email', 'telefon']);
    const pole = el.querySelector('[data-klucz="email"]') as HTMLElement;
    expect(pole.getAttribute('tabindex')).toBe('0');
    expect(pole.getAttribute('aria-label')).toContain('pozycja 2 z 3');
    expect(pole.getAttribute('aria-roledescription')).toBeTruthy();
    expect(el.querySelector('[role="status"][aria-live="polite"]')).not.toBeNull();
    expect(el.querySelector('[role="toolbar"]')).not.toBeNull();
  });

  it('klawiatura: Spacja chwyta, strzałka przesuwa, Spacja upuszcza — z komunikatami', async () => {
    const { el, fixture } = await start();
    klawisz(el, 'telefon', ' ');
    fixture.detectChanges();
    expect(komunikat(el)).toContain('Chwycono Telefon');
    klawisz(el, 'telefon', 'ArrowUp');
    fixture.detectChanges();
    expect(kolejnosc(el)).toEqual(['nazwa', 'telefon', 'email']);
    expect(komunikat(el)).toContain('pozycja 2 z 3');
    klawisz(el, 'telefon', ' ');
    fixture.detectChanges();
    expect(komunikat(el)).toContain('Upuszczono');
  });

  it('Escape anuluje przesunięcie', async () => {
    const { el, fixture } = await start();
    klawisz(el, 'nazwa', ' ');
    klawisz(el, 'nazwa', 'ArrowDown');
    fixture.detectChanges();
    expect(kolejnosc(el)).toEqual(['email', 'nazwa', 'telefon']);
    klawisz(el, 'nazwa', 'Escape');
    fixture.detectChanges();
    expect(kolejnosc(el)).toEqual(['nazwa', 'email', 'telefon']);
    expect(komunikat(el)).toContain('Anulowano');
  });

  it('strzałki bez chwytu tylko przenoszą fokus; Ctrl+Z cofa zmianę', async () => {
    const { el, fixture } = await start();
    klawisz(el, 'nazwa', 'ArrowDown');
    expect(kolejnosc(el)).toEqual(['nazwa', 'email', 'telefon']);
    klawisz(el, 'email', 'Delete');
    fixture.detectChanges();
    expect(kolejnosc(el)).toEqual(['nazwa', 'telefon']);
    klawisz(el, 'nazwa', 'z', { ctrlKey: true });
    fixture.detectChanges();
    expect(kolejnosc(el)).toEqual(['nazwa', 'email', 'telefon']);
  });

  it('Alt+strzałka zmienia szerokość, a pola wymaganego nie można ukryć', async () => {
    const { el, fixture } = await start();
    klawisz(el, 'email', 'ArrowLeft', { altKey: true });
    fixture.detectChanges();
    expect(komunikat(el)).toContain('11 z 12');
    expect(el.querySelector('[data-klucz="email"]')?.getAttribute('aria-label')).toContain(
      'szerokość 11 z 12',
    );
    klawisz(el, 'nazwa', 'Delete');
    fixture.detectChanges();
    expect(kolejnosc(el)).toContain('nazwa');
    expect(komunikat(el)).toContain('nie można ukryć');
  });

  it('paleta ukrytych pól przywraca pole, a panel pola blokuje ukrycie wymaganego', async () => {
    const { el, fixture } = await start();
    klawisz(el, 'telefon', 'Delete');
    fixture.detectChanges();
    const przywroc = Array.from(el.querySelectorAll('.paleta button')).find((b) =>
      b.textContent?.includes('Telefon'),
    ) as HTMLButtonElement;
    przywroc.click();
    fixture.detectChanges();
    expect(kolejnosc(el)).toContain('telefon');
    (el.querySelector('[data-klucz="nazwa"]') as HTMLElement).click();
    fixture.detectChanges();
    const widoczne = el.querySelector('.panel input[type="checkbox"]:not([disabled])');
    expect(el.querySelector('.panel input[type="checkbox"][disabled]')).not.toBeNull();
    expect(
      widoczne === null || widoczne.closest('label')?.textContent?.includes('Widoczne') !== true,
    ).toBe(true);
  });

  it('odrzuca etykietę z HTML i nie zmienia układu', async () => {
    const { el, fixture } = await start();
    (el.querySelector('[data-klucz="email"]') as HTMLElement).click();
    fixture.detectChanges();
    const input = el.querySelector('.panel input[type="text"]') as HTMLInputElement;
    input.value = '<img src=x onerror=alert(1)>';
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('< >');
    expect(el.querySelector('[data-klucz="email"] .etykieta')?.textContent).toBe('E-mail');
    expect(el.querySelector('img')).toBeNull();
  });

  it('zapis wysyła układ jako nowy osobisty (POST), a przy istniejącym — PUT z oczekiwaną wersją', async () => {
    const { el, fixture, http } = await start();
    klawisz(el, 'email', 'Delete');
    fixture.detectChanges();
    const zapisz = Array.from(el.querySelectorAll('.pasek button')).find((b) =>
      b.textContent?.includes('Zapisz układ'),
    ) as HTMLButtonElement;
    expect(zapisz.disabled).toBe(false);
    zapisz.click();
    http.expectOne((r) => r.method === 'GET' && r.url === '/api/v1/uklady').flush([]);
    await fixture.whenStable();
    await tick();
    const post = http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/uklady');
    expect(post.request.body.zakres).toBe('ja');
    expect(
      post.request.body.uklad.pola.find((p: { klucz: string }) => p.klucz === 'email').widoczne,
    ).toBe(false);
    post.flush({ id: 'u1', aktywny: true });
    await fixture.whenStable();
    await tick();
  });

  it('konflikt wersji (409) pokazuje czytelny komunikat', async () => {
    const { el, fixture, http } = await start();
    klawisz(el, 'email', 'Delete');
    fixture.detectChanges();
    (
      Array.from(el.querySelectorAll('.pasek button')).find((b) =>
        b.textContent?.includes('Zapisz układ'),
      ) as HTMLButtonElement
    ).click();
    http
      .expectOne((r) => r.method === 'GET' && r.url === '/api/v1/uklady')
      .flush([{ id: 'u1', zakres: 'ja', aktywny: true, nazwa: 'Mój', wersja: 3 }]);
    await fixture.whenStable();
    await tick();
    const put = http.expectOne((r) => r.method === 'PUT' && r.url === '/api/v1/uklady/u1');
    expect(put.request.body.oczekiwanaWersja).toBe(3);
    put.flush({}, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('zmieniony w międzyczasie');
  });

  it('układ firmy jest dostępny tylko z uprawnieniem uklady.firma', async () => {
    const bez = await start();
    expect(bez.el.querySelector('option[value="firma"]')).toBeNull();
    TestBed.resetTestingModule();
    const z = await start('formularz', ['uklady.preferencje', 'uklady.firma']);
    expect(z.el.querySelector('option[value="firma"]')).not.toBeNull();
  });
});

describe('UkladEdytor (lista)', () => {
  it('przesuwa kolumny i zmienia szerokość klawiaturą', async () => {
    const { el, fixture } = await start('lista');
    expect(kolejnosc(el)).toEqual(['nazwa', 'email', 'telefon']);
    klawisz(el, 'telefon', ' ');
    klawisz(el, 'telefon', 'ArrowLeft');
    fixture.detectChanges();
    expect(kolejnosc(el)).toEqual(['nazwa', 'telefon', 'email']);
    klawisz(el, 'telefon', 'ArrowRight', { altKey: true });
    fixture.detectChanges();
    expect(komunikat(el)).toMatch(/Szerokość kolumny Telefon: \d+ px/);
  });
});
