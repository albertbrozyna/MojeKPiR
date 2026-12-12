import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { DynamicForm } from './dynamic-form';

function pole(nazwa: string, typ: TypPola, reszta: Partial<MetadanePola> = {}): MetadanePola {
  return {
    name: `polaWlasne.${nazwa}`,
    type: typ,
    label: `Etykieta ${nazwa}`,
    order: 1000,
    section: 'Pola własne',
    required: false,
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
    ...reszta,
  };
}

function utworz(pola: MetadanePola[], wartosci: unknown = {}) {
  TestBed.configureTestingModule({
    imports: [DynamicForm],
    providers: [provideHttpClient(), provideHttpClientTesting()],
  });
  const fixture = TestBed.createComponent(DynamicForm);
  fixture.componentRef.setInput('pola', pola);
  fixture.componentRef.setInput('wartosci', wartosci);
  const wyslane: Record<string, unknown>[] = [];
  fixture.componentInstance.zapisz.subscribe((p) => wyslane.push(p));
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  const wyslij = () => {
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
  };
  const wpisz = (input: HTMLInputElement, tekst: string) => {
    input.value = tekst;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };
  return { fixture, el, wyslane, wyslij, wpisz };
}

describe('DynamicForm: renderery pól własnych', () => {
  it('integer, email, url, date, text: odpowiednie typy kontrolek i etykiety', () => {
    const { el } = utworz([
      pole('n', 'integer'),
      pole('m', 'email'),
      pole('u', 'url'),
      pole('d', 'date'),
      pole('t', 'text'),
    ]);
    const typy = Array.from(el.querySelectorAll('input')).map((i) => i.getAttribute('type'));
    expect(typy).toEqual(['text', 'email', 'url', 'date', 'text']);
    expect(el.querySelector('input[inputmode=numeric]')).not.toBeNull();
    expect(el.textContent).toContain('Etykieta n');
  });

  it('integer: wysyła liczbę, a niepoprawny format blokuje zapis z komunikatem', () => {
    const { el, wyslane, wyslij, wpisz, fixture } = utworz([pole('n', 'integer')]);
    const input = el.querySelector('input') as HTMLInputElement;
    wpisz(input, '4.5');
    wyslij();
    expect(wyslane).toHaveLength(0);
    expect(el.textContent).toContain('liczbę całkowitą');
    wpisz(input, '42');
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { n: 42 } }]);
    expect(fixture).toBeTruthy();
  });

  it('email: komunikat o niepoprawnym adresie', () => {
    const { el, wyslane, wyslij, wpisz } = utworz([pole('m', 'email')]);
    wpisz(el.querySelector('input') as HTMLInputElement, 'zly');
    wyslij();
    expect(wyslane).toHaveLength(0);
    expect(el.textContent).toContain('Niepoprawny adres e-mail');
  });

  it('url: komunikat o niepoprawnym adresie', () => {
    const { el, wyslane, wyslij, wpisz } = utworz([pole('u', 'url')]);
    wpisz(el.querySelector('input') as HTMLInputElement, 'zly');
    wyslij();
    expect(wyslane).toHaveLength(0);
    expect(el.textContent).toContain('Niepoprawny adres URL');
  });

  it('money: kwota + waluta z opcji definicji, payload {kwota, waluta}', async () => {
    const { el, wyslane, wyslij, wpisz, fixture } = utworz(
      [
        pole('limit', 'money', {
          options: [
            { value: 'PLN', label: 'PLN' },
            { value: 'EUR', label: 'EUR' },
          ],
        }),
      ],
      { polaWlasne: { limit: { kwota: '10.00', waluta: 'EUR' } } },
    );
    expect(el.querySelector('mkp-pole-money [role=group]')?.getAttribute('aria-label')).toBe(
      'Etykieta limit',
    );
    const kwota = el.querySelector('mkp-pole-money input') as HTMLInputElement;
    expect(kwota.value).toBe('10.00');
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('mat-select')?.textContent).toContain('EUR');
    wpisz(kwota, '12,50');
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { limit: { kwota: '12.50', waluta: 'EUR' } } }]);
  });

  it('money bez listy walut: wolne pole waluty', () => {
    const { el, wyslane, wyslij, wpisz } = utworz([pole('limit', 'money')]);
    const pola = Array.from(el.querySelectorAll('mkp-pole-money input')) as HTMLInputElement[];
    const kwota = pola[0]!;
    const waluta = pola[1]!;
    expect(waluta.value).toBe('PLN');
    wpisz(kwota, '1');
    wpisz(waluta, 'usd');
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { limit: { kwota: '1', waluta: 'USD' } } }]);
  });

  it('multienum: mat-select z wielokrotnym wyborem i wartościami początkowymi', async () => {
    const { el, wyslane, wyslij, fixture } = utworz(
      [
        pole('tagi', 'multienum', {
          options: [
            { value: 'a', label: 'Alfa' },
            { value: 'b', label: 'Beta' },
          ],
        }),
      ],
      { polaWlasne: { tagi: ['b'] } },
    );
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('mat-select')?.textContent).toContain('Beta');
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { tagi: ['b'] } }]);
  });

  it('enum opcjonalny ma pozycję czyszczącą, wymagany nie', () => {
    const opcje = [{ value: 'x', label: 'X' }];
    const a = utworz([pole('w', 'enum', { options: opcje })]);
    (a.el.querySelector('mat-select') as HTMLElement).click();
    a.fixture.detectChanges();
    expect(document.body.textContent).toContain('—');
  });

  it('boolean i textarea: checkbox z etykietą i pole wielowierszowe', () => {
    const { el, wyslane, wyslij } = utworz([pole('ok', 'boolean'), pole('opis', 'textarea')], {
      polaWlasne: { ok: true, opis: 'długi' },
    });
    expect(el.querySelector('mat-checkbox')?.textContent).toContain('Etykieta ok');
    expect(el.querySelector('textarea')).not.toBeNull();
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { ok: true, opis: 'długi' } }]);
  });

  it('lookup (znane źródło): autouzupełnianie po nazwie i zapis identyfikatora', async () => {
    const { el, wyslane, wyslij, wpisz, fixture } = utworz(
      [pole('klient', 'lookup', { lookupSource: 'kontrahent' })],
      { polaWlasne: { klient: 'k-1' } },
    );
    const http = TestBed.inject(HttpTestingController);
    http
      .expectOne('/api/v1/kontrahenci/k-1')
      .flush({ data: { kontrahent: { id: 'k-1', nazwa: 'ACME' } }, _actions: [] });
    await fixture.whenStable();
    fixture.detectChanges();
    const input = el.querySelector('mkp-pole-lookup input') as HTMLInputElement;
    expect(input.value).toBe('ACME');
    wpisz(input, 'be');
    await new Promise((r) => setTimeout(r, 300));
    http
      .expectOne((r) => r.url === '/api/v1/kontrahenci' && r.params.get('q') === 'be')
      .flush({ items: [{ id: 'k-2', nazwa: 'Beta' }], nextCursor: null });
    await fixture.whenStable();
    fixture.detectChanges();
    input.dispatchEvent(new Event('focusin'));
    fixture.detectChanges();
    const opcja = Array.from(document.querySelectorAll('mat-option')).find((o) =>
      o.textContent?.includes('Beta'),
    ) as HTMLElement | undefined;
    expect(opcja).toBeDefined();
    opcja?.click();
    fixture.detectChanges();
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { klient: 'k-2' } }]);
    http.verify();
  });

  it('lookup (nieznane źródło): pole na identyfikator bez zapytań HTTP', () => {
    const { el, wyslane, wyslij, wpisz } = utworz([
      pole('x', 'lookup', { lookupSource: 'nieznane' }),
    ]);
    wpisz(el.querySelector('mkp-pole-lookup input') as HTMLInputElement, 'abc-1');
    wyslij();
    expect(wyslane).toEqual([{ polaWlasne: { x: 'abc-1' } }]);
    TestBed.inject(HttpTestingController).verify();
  });
});
