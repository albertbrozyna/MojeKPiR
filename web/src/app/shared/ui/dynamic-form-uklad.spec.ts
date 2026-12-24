import { TestBed } from '@angular/core/testing';
import { MetadanePola } from '../../core/ui-engine/models';
import { UkladModel, UkladPole } from '../../core/uklady/uklad-model';
import { DynamicForm } from './dynamic-form';

function pole(nazwa: string, reszta: Partial<MetadanePola> = {}): MetadanePola {
  return {
    name: nazwa,
    type: 'text',
    label: nazwa,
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
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
    ...reszta,
  };
}

function up(klucz: string, reszta: Partial<UkladPole> = {}): UkladPole {
  return {
    klucz,
    widoczne: true,
    etykieta: null,
    kolejnosc: 0,
    sekcja: 'g',
    wiersz: null,
    kolumna: null,
    szerokosc: null,
    wyrownanie: null,
    polozenie: null,
    tylkoDoOdczytu: null,
    podpowiedz: null,
    ...reszta,
  };
}

function uklad(reszta: Partial<UkladModel>): UkladModel {
  return {
    wersjaSchematu: 1,
    zakladki: [],
    sekcje: [
      { id: 'g', etykieta: 'Dane', zakladka: null, kolejnosc: 0, kolumny: 12, zwinieta: false },
    ],
    pola: [],
    kolumny: [],
    sortowanie: null,
    ...reszta,
  };
}

function utworz(pola: MetadanePola[], u: UkladModel | null, wartosci: unknown = {}) {
  TestBed.configureTestingModule({ imports: [DynamicForm] });
  const fixture = TestBed.createComponent(DynamicForm);
  fixture.componentRef.setInput('pola', pola);
  fixture.componentRef.setInput('wartosci', wartosci);
  fixture.componentRef.setInput('uklad', u);
  const wyslane: Record<string, unknown>[] = [];
  fixture.componentInstance.zapisz.subscribe((p) => wyslane.push(p));
  fixture.detectChanges();
  return { fixture, wyslane, el: fixture.nativeElement as HTMLElement };
}

describe('DynamicForm z układem (ADR-062)', () => {
  const POLA = [pole('a'), pole('b'), pole('c')];

  it('nie renderuje pola ukrytego w układzie, ale nadal wysyła jego wartość', () => {
    const { fixture, wyslane, el } = utworz(
      POLA,
      uklad({
        pola: [
          up('a', { kolejnosc: 1 }),
          up('b', { kolejnosc: 2, widoczne: false }),
          up('c', { kolejnosc: 3 }),
        ],
      }),
      { a: 'x', b: 'zachowane', c: 'z' },
    );
    expect(el.querySelectorAll('input').length).toBe(2);
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(wyslane[0]).toMatchObject({ a: 'x', b: 'zachowane', c: 'z' });
  });

  it('stosuje kolejność pól z układu', () => {
    const { el } = utworz(
      POLA,
      uklad({
        pola: [up('c', { kolejnosc: 1 }), up('a', { kolejnosc: 2 }), up('b', { kolejnosc: 3 })],
      }),
    );
    const etykiety = Array.from(el.querySelectorAll('mat-label')).map((e) => e.textContent?.trim());
    expect(etykiety).toEqual(['c', 'a', 'b']);
  });

  it('etykieta z HTML jest wstawiana jako tekst, a nie znaczniki', () => {
    const { el } = utworz(
      [pole('a', { label: '<img src=x onerror=alert(1)>' })],
      uklad({ pola: [up('a')] }),
    );
    expect(el.querySelector('img')).toBeNull();
    expect(el.textContent).toContain('<img');
  });

  it('zakładki: tablist, przełączanie klawiaturą pokazuje tylko pola aktywnej zakładki', () => {
    const u = uklad({
      zakladki: [
        { id: 't1', etykieta: 'Pierwsza', kolejnosc: 1 },
        { id: 't2', etykieta: 'Druga', kolejnosc: 2 },
      ],
      sekcje: [
        { id: 's1', etykieta: 'S1', zakladka: 't1', kolejnosc: 1, kolumny: 12, zwinieta: false },
        { id: 's2', etykieta: 'S2', zakladka: 't2', kolejnosc: 2, kolumny: 12, zwinieta: false },
      ],
      pola: [up('a', { sekcja: 's1' }), up('b', { sekcja: 's2' }), up('c', { sekcja: 's2' })],
    });
    const { fixture, el } = utworz(POLA, u);
    expect(el.querySelector('[role="tablist"]')).not.toBeNull();
    const taby = Array.from(el.querySelectorAll('[role="tab"]'));
    expect(taby).toHaveLength(2);
    expect(taby[0]?.getAttribute('aria-selected')).toBe('true');
    expect(el.querySelectorAll('input').length).toBe(1);
    taby[0]?.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();
    expect(el.querySelectorAll('input').length).toBe(2);
  });

  it('pole spoza układu trafia do sekcji zapasowej i nie ginie', () => {
    const { el } = utworz(POLA, uklad({ pola: [up('a')] }));
    expect(el.querySelectorAll('input').length).toBe(3);
  });

  it('szerokość pola w siatce ustawia rozpiętość kolumn', () => {
    const { el } = utworz(
      POLA,
      uklad({
        sekcje: [
          { id: 'g', etykieta: 'Dane', zakladka: null, kolejnosc: 0, kolumny: 12, zwinieta: false },
        ],
        pola: [up('a', { szerokosc: 6 }), up('b', { szerokosc: 6 }), up('c')],
      }),
    );
    const style = Array.from(el.querySelectorAll<HTMLElement>('.siatka > *'))
      .map((e) => e.getAttribute('style') ?? '')
      .join('|');
    expect(style).toContain('span 6');
  });
});
