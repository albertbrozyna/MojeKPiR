import { TestBed } from '@angular/core/testing';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { DynamicForm } from './dynamic-form';

function pole(
  nazwa: string,
  typ: TypPola = 'text',
  reszta: Partial<MetadanePola> = {},
): MetadanePola {
  return {
    name: nazwa,
    type: typ,
    label: nazwa,
    order: 1,
    section: 'Sekcja',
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

const POLA: MetadanePola[] = [
  pole('nazwa', 'text', { required: true, maxLength: 5 }),
  pole('rodzaj', 'enum', {
    options: [
      { value: 'Brak', label: 'Brak' },
      { value: 'Nip', label: 'NIP' },
    ],
  }),
  pole('id', 'text', {
    visibleWhen: { field: 'rodzaj', operator: 'ne', values: ['Brak'] },
    requiredWhen: { field: 'rodzaj', operator: 'ne', values: ['Brak'] },
  }),
  pole('adres.miasto'),
];

function utworz(wartosci: unknown = { rodzaj: 'Brak' }) {
  TestBed.configureTestingModule({ imports: [DynamicForm] });
  const fixture = TestBed.createComponent(DynamicForm);
  fixture.componentRef.setInput('pola', POLA);
  fixture.componentRef.setInput('wartosci', wartosci);
  const wyslane: Record<string, unknown>[] = [];
  fixture.componentInstance.zapisz.subscribe((p) => wyslane.push(p));
  fixture.detectChanges();
  return { fixture, wyslane, el: fixture.nativeElement as HTMLElement };
}

describe('DynamicForm', () => {
  it('renderuje widoczne pola z metadanych i ukrywa pole z visibleWhen', () => {
    const { el } = utworz();
    expect(el.textContent).toContain('nazwa');
    expect(el.textContent).toContain('adres.miasto');
    expect(el.querySelectorAll('input').length).toBe(2); // nazwa + adres.miasto (id ukryte, rodzaj to select)
  });

  it('nie wysyła formularza z błędami UX i pokazuje komunikat', () => {
    const { fixture, wyslane, el } = utworz();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(wyslane).toHaveLength(0);
    expect(el.textContent).toContain('Pole wymagane.');
  });

  it('wysyła zagnieżdżony payload bez ukrytych pól', () => {
    const { fixture, wyslane, el } = utworz({
      rodzaj: 'Brak',
      nazwa: 'ACME',
      'adres.miasto': 'W',
      adres: { miasto: 'W' },
    });
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(wyslane).toEqual([{ nazwa: 'ACME', rodzaj: 'Brak', adres: { miasto: 'W' } }]);
  });

  it('pole tylko do odczytu (editable=false) blokuje zapis', () => {
    TestBed.configureTestingModule({ imports: [DynamicForm] });
    const fixture = TestBed.createComponent(DynamicForm);
    fixture.componentRef.setInput(
      'pola',
      POLA.map((p) => ({ ...p, editable: false })),
    );
    fixture.detectChanges();
    expect(
      (fixture.nativeElement as HTMLElement)
        .querySelector('button[type=submit]')
        ?.hasAttribute('disabled'),
    ).toBe(true);
  });

  it('błędy serwera są mapowane na pola', () => {
    const { fixture, el } = utworz();
    fixture.componentRef.setInput('bledySerwera', {
      status: 400,
      komunikat: 'Dane niepoprawne.',
      kod: null,
      traceId: 'tr-1',
      bledyPol: { nazwa: ['Zajęta.'] },
      bledyOgolne: [],
    });
    fixture.detectChanges();
    expect(el.textContent).toContain('Zajęta.');
    expect(el.textContent).toContain('tr-1');
  });

  it('tryb tylkoPola: bez przycisku zapisu, wartości zbiera rodzic przez zbierz()', () => {
    const { fixture, el } = utworz({ rodzaj: 'Brak', nazwa: '' });
    fixture.componentRef.setInput('tylkoPola', true);
    fixture.detectChanges();
    expect(el.querySelector('button[type="submit"]')).toBeNull();
    expect(fixture.componentInstance.zbierz()).toBeNull();
    fixture.componentRef.setInput('wartosci', { rodzaj: 'Brak', nazwa: 'ACME' });
    fixture.detectChanges();
    expect(fixture.componentInstance.zbierz()).toMatchObject({ nazwa: 'ACME', rodzaj: 'Brak' });
  });
});
