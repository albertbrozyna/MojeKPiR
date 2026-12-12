import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Definicja, KatalogTypow } from './modele';
import { PolaWlasne } from './pola-wlasne';

const KATALOG: KatalogTypow = {
  typy: [
    {
      klucz: 'text',
      nazwa: 'Tekst',
      typUi: 'text',
      schematOpcji: { properties: { maxLength: { type: 'integer' } } },
      schematWartosci: {},
      operatoryFiltra: ['eq'],
      sortowalny: true,
    },
    {
      klucz: 'integer',
      nazwa: 'Liczba całkowita',
      typUi: 'integer',
      schematOpcji: { properties: { min: { type: 'number' } } },
      schematWartosci: {},
      operatoryFiltra: ['eq'],
      sortowalny: true,
    },
    {
      klucz: 'reference',
      nazwa: 'Referencja',
      typUi: 'lookup',
      schematOpcji: { required: ['encja'], properties: { encja: { type: 'string' } } },
      schematWartosci: {},
      operatoryFiltra: ['eq'],
      sortowalny: false,
    },
    {
      klucz: 'bool',
      nazwa: 'Tak/Nie',
      typUi: 'boolean',
      schematOpcji: { properties: {} },
      schematWartosci: {},
      operatoryFiltra: ['eq'],
      sortowalny: true,
    },
  ],
  encje: [{ klucz: 'kontrahent', nazwa: 'Kontrahent' }],
  celeReferencji: ['kontrahent'],
};

function def(id: string, klucz: string, reszta: Partial<Definicja> = {}): Definicja {
  return {
    id,
    typEncji: 'kontrahent',
    klucz,
    etykieta: `Pole ${klucz}`,
    typ: 'text',
    wymagane: false,
    domyslna: null,
    kolejnosc: 10,
    grupa: null,
    opcje: null,
    wrazliwe: false,
    przeszukiwalne: false,
    zarchiwizowana: false,
    ...reszta,
  };
}

describe('PolaWlasne (ekran zarządzania definicjami)', () => {
  async function start(
    lista: Definicja[] = [def('1', 'a'), def('2', 'b', { typ: 'integer', wymagane: true })],
  ) {
    TestBed.configureTestingModule({
      imports: [PolaWlasne],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(PolaWlasne);
    fixture.detectChanges();
    http.expectOne('/api/v1/pola-wlasne/typy').flush(KATALOG);
    await fixture.whenStable();
    http
      .expectOne(
        (r) =>
          r.url === '/api/v1/pola-wlasne/definicje' &&
          r.params.get('typEncji') === 'kontrahent' &&
          r.params.get('zarchiwizowane') === 'false',
      )
      .flush(lista);
    await fixture.whenStable();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const przycisk = (tekst: string) =>
      Array.from(el.querySelectorAll('button')).find(
        (b) => b.textContent?.includes(tekst) || b.getAttribute('aria-label')?.includes(tekst),
      ) as HTMLButtonElement;
    return { http, fixture, el, przycisk };
  }

  it('wyświetla definicje z nazwą typu z katalogu i cechami; przyciski mają etykiety dostępności', async () => {
    const { el, przycisk } = await start();
    const wiersze = el.querySelectorAll('tbody tr');
    expect(wiersze).toHaveLength(2);
    expect(wiersze[0]?.textContent).toContain('Tekst');
    expect(wiersze[1]?.textContent).toContain('Liczba całkowita');
    expect(wiersze[1]?.textContent).toContain('wymagane');
    expect(przycisk('Edytuj: Pole a')).toBeTruthy();
    expect(przycisk('Przesuń wyżej: Pole a').disabled).toBe(true);
    expect(przycisk('Przesuń niżej: Pole b').disabled).toBe(true);
    expect(el.querySelector('caption')).not.toBeNull();
  });

  it('tworzy nowe pole z opcjami ze schematu typu (POST z Idempotency-Key)', async () => {
    const { el, http, fixture, przycisk } = await start();
    przycisk('Nowe pole').click();
    fixture.detectChanges();
    const form = el.querySelector('mkp-definicja-formularz form') as HTMLFormElement;
    expect(form.getAttribute('aria-label')).toBe('Nowe pole własne');
    const wpisz = (nazwa: string, v: string) => {
      const i = form.querySelector(`input[formcontrolname=${nazwa}]`) as HTMLInputElement;
      i.value = v;
      i.dispatchEvent(new Event('input'));
    };
    wpisz('klucz', 'sztuk');
    wpisz('etykieta', 'Sztuk');
    (form.querySelector('mat-select[formcontrolname=typ]') as HTMLElement).click();
    fixture.detectChanges();
    (
      Array.from(document.querySelectorAll('mat-option')).find((o) =>
        o.textContent?.includes('Liczba całkowita'),
      ) as HTMLElement
    ).click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(form.textContent).toContain('Minimum');
    const min = Array.from(form.querySelectorAll('mkp-opcje-edytor input'))[0] as HTMLInputElement;
    min.value = '1';
    min.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    form.dispatchEvent(new Event('submit'));
    const post = http.expectOne(
      (r) => r.method === 'POST' && r.url === '/api/v1/pola-wlasne/definicje',
    );
    expect(post.request.headers.has('Idempotency-Key')).toBe(true);
    expect(post.request.body).toMatchObject({
      typEncji: 'kontrahent',
      klucz: 'sztuk',
      etykieta: 'Sztuk',
      typ: 'integer',
      wymagane: false,
      wrazliwe: false,
      przeszukiwalne: false,
      opcje: { min: 1 },
      domyslna: null,
    });
    post.flush(def('3', 'sztuk', { typ: 'integer' }), { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/v1/pola-wlasne/definicje').flush([]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('mkp-definicja-formularz')).toBeNull();
  });

  it('walidacja lokalna: zły klucz nie wysyła żądania i pokazuje komunikat', async () => {
    const { el, http, fixture, przycisk } = await start();
    przycisk('Nowe pole').click();
    fixture.detectChanges();
    const form = el.querySelector('mkp-definicja-formularz form') as HTMLFormElement;
    const klucz = form.querySelector('input[formcontrolname=klucz]') as HTMLInputElement;
    klucz.value = 'Zly Klucz';
    klucz.dispatchEvent(new Event('input'));
    form.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(form.textContent).toContain('Klucz: małe litery');
    http.expectNone((r) => r.method === 'POST');
  });

  it('błąd serwera (400) jest pokazany przy opcjach, formularz zostaje otwarty', async () => {
    const { el, http, fixture, przycisk } = await start();
    przycisk('Nowe pole').click();
    fixture.detectChanges();
    const form = el.querySelector('mkp-definicja-formularz form') as HTMLFormElement;
    const wpisz = (nazwa: string, v: string) => {
      const i = form.querySelector(`input[formcontrolname=${nazwa}]`) as HTMLInputElement;
      i.value = v;
      i.dispatchEvent(new Event('input'));
    };
    wpisz('klucz', 'ref');
    wpisz('etykieta', 'Ref');
    (form.querySelector('mat-select[formcontrolname=typ]') as HTMLElement).click();
    fixture.detectChanges();
    (
      Array.from(document.querySelectorAll('mat-option')).find((o) =>
        o.textContent?.includes('Referencja'),
      ) as HTMLElement
    ).click();
    await fixture.whenStable();
    fixture.detectChanges();
    form.dispatchEvent(new Event('submit'));
    http
      .expectOne((r) => r.method === 'POST')
      .flush(
        {
          title: 'Definicja pola jest niepoprawna.',
          errors: { opcje: ['Opcja encja jest wymagana.'] },
        },
        { status: 400, statusText: 'Bad Request' },
      );
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('mkp-definicja-formularz')?.textContent).toContain(
      'Opcja encja jest wymagana.',
    );
    expect(el.querySelector('mkp-definicja-formularz [role=alert]')).not.toBeNull();
  });

  it('edycja: klucz i typ zablokowane, PUT bez klucza/typu', async () => {
    const { el, http, fixture, przycisk } = await start();
    przycisk('Edytuj: Pole a').click();
    fixture.detectChanges();
    const form = el.querySelector('mkp-definicja-formularz form') as HTMLFormElement;
    expect((form.querySelector('input[formcontrolname=klucz]') as HTMLInputElement).disabled).toBe(
      true,
    );
    const etykieta = form.querySelector('input[formcontrolname=etykieta]') as HTMLInputElement;
    etykieta.value = 'Nowa etykieta';
    etykieta.dispatchEvent(new Event('input'));
    form.dispatchEvent(new Event('submit'));
    const put = http.expectOne(
      (r) => r.method === 'PUT' && r.url === '/api/v1/pola-wlasne/definicje/1',
    );
    expect(put.request.body).toMatchObject({ etykieta: 'Nowa etykieta', przeszukiwalne: false });
    expect(put.request.body).not.toHaveProperty('klucz');
    expect(put.request.body).not.toHaveProperty('typ');
    put.flush(def('1', 'a'));
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/v1/pola-wlasne/definicje').flush([]);
  });

  it('archiwizuje definicję i odświeża listę', async () => {
    const { http, fixture, przycisk } = await start();
    przycisk('Archiwizuj: Pole a').click();
    http
      .expectOne(
        (r) => r.method === 'POST' && r.url === '/api/v1/pola-wlasne/definicje/1/archiwizuj',
      )
      .flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/v1/pola-wlasne/definicje').flush([def('2', 'b')]);
    await fixture.whenStable();
    fixture.detectChanges();
    http.verify();
  });

  it('zarchiwizowane: lista z flagą i akcja Przywróć zamiast edycji i kolejności', async () => {
    const { el, http, fixture, przycisk } = await start();
    const checkbox = el.querySelector('mat-checkbox input') as HTMLInputElement;
    checkbox.click();
    http
      .expectOne(
        (r) =>
          r.url === '/api/v1/pola-wlasne/definicje' && r.params.get('zarchiwizowane') === 'true',
      )
      .flush([def('9', 'stare', { zarchiwizowana: true })]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(przycisk('Edytuj: Pole stare')).toBeUndefined();
    przycisk('Przywróć: Pole stare').click();
    http
      .expectOne((r) => r.url === '/api/v1/pola-wlasne/definicje/9/przywroc')
      .flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/v1/pola-wlasne/definicje').flush([]);
  });

  it('zmiana kolejności wysyła pełną listę identyfikatorów (przycisk, dostępny z klawiatury)', async () => {
    const { http, fixture, przycisk } = await start();
    przycisk('Przesuń wyżej: Pole b').click();
    const put = http.expectOne(
      (r) => r.method === 'PUT' && r.url === '/api/v1/pola-wlasne/definicje/kolejnosc',
    );
    expect(put.request.body).toEqual({ typEncji: 'kontrahent', ids: ['2', '1'] });
    put.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http
      .expectOne((r) => r.url === '/api/v1/pola-wlasne/definicje')
      .flush([def('2', 'b'), def('1', 'a')]);
    await fixture.whenStable();
    fixture.detectChanges();
  });

  it('brak uprawnień (403) pokazuje komunikat zamiast tabeli', async () => {
    TestBed.configureTestingModule({
      imports: [PolaWlasne],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(PolaWlasne);
    fixture.detectChanges();
    http.expectOne('/api/v1/pola-wlasne/typy').flush({}, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable();
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Brak uprawnień');
    expect(el.querySelector('table')).toBeNull();
  });
});
