import { HttpErrorResponse } from '@angular/common/http';
import { FormControl } from '@angular/forms';
import {
  czyPoprawnyNip,
  czyWidoczne,
  czyWymagane,
  ewaluujWarunek,
  mapujProblem,
  splaszcz,
  walidatorPola,
  zbudujPayload,
} from './engine';
import { MetadanePola, TypPola, WarunekPola } from './models';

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

const warunek = (operator: string, values: string[] | null, field = 'x'): WarunekPola => ({
  field,
  operator,
  values,
});

describe('ewaluacja warunków (macierz operatorów)', () => {
  it.each([
    ['eq', ['a'], 'a', true],
    ['eq', ['a'], 'b', false],
    ['eq', null, 'a', false],
    ['ne', ['a'], 'b', true],
    ['ne', ['a'], 'a', false],
    ['in', ['a', 'b'], 'b', true],
    ['in', ['a', 'b'], 'c', false],
    ['notEmpty', null, 'x', true],
    ['notEmpty', null, '  ', false],
    ['nieznany', ['a'], 'a', false],
  ])('%s %j dla "%s" → %s', (operator, values, aktualna, oczekiwane) => {
    expect(ewaluujWarunek(warunek(operator, values as string[] | null), { x: aktualna })).toBe(
      oczekiwane,
    );
  });

  it('brak warunku = prawda; pola boolean i liczby sprowadzane do tekstu', () => {
    expect(ewaluujWarunek(null, {})).toBe(true);
    expect(ewaluujWarunek(warunek('eq', ['true']), { x: true })).toBe(true);
    expect(ewaluujWarunek(warunek('eq', ['5']), { x: 5 })).toBe(true);
  });
});

describe('widoczność i wymagalność', () => {
  const identyfikator = pole('id', 'text', {
    visibleWhen: warunek('ne', ['Brak'], 'rodzaj'),
    requiredWhen: warunek('ne', ['Brak'], 'rodzaj'),
  });

  it('ukryte pole nie jest wymagane, widoczne z requiredWhen — tak', () => {
    expect(czyWidoczne(identyfikator, { rodzaj: 'Brak' })).toBe(false);
    expect(czyWymagane(identyfikator, { rodzaj: 'Brak' })).toBe(false);
    expect(czyWidoczne(identyfikator, { rodzaj: 'Nip' })).toBe(true);
    expect(czyWymagane(identyfikator, { rodzaj: 'Nip' })).toBe(true);
  });

  it('visible=false z backendu zawsze ukrywa pole', () => {
    expect(czyWidoczne(pole('a', 'text', { visible: false }), {})).toBe(false);
  });
});

describe('walidator pola (UX)', () => {
  const sprawdz = (p: MetadanePola, wartosc: unknown, wartosci: Record<string, unknown> = {}) =>
    walidatorPola(p, () => wartosci)(new FormControl(wartosc));

  it('wymagane, maxLength, pattern, zakres liczby, NIP', () => {
    expect(sprawdz(pole('n', 'text', { required: true }), '')).toEqual({ required: true });
    expect(sprawdz(pole('n', 'text', { maxLength: 3 }), 'abcd')).toHaveProperty('maxlength');
    expect(sprawdz(pole('k', 'text', { pattern: '^\\d{2}-\\d{3}$' }), '1-23')).toHaveProperty(
      'pattern',
    );
    expect(sprawdz(pole('k', 'text', { pattern: '^\\d{2}-\\d{3}$' }), '00-001')).toBeNull();
    expect(sprawdz(pole('t', 'decimal', { min: 0, max: 365 }), '400')).toHaveProperty('max');
    expect(sprawdz(pole('t', 'decimal', { min: 0, max: 365 }), '14')).toBeNull();
    expect(sprawdz(pole('t', 'money'), 'abc')).toHaveProperty('number');
    expect(sprawdz(pole('n', 'nip'), '1234567890')).toHaveProperty('nip');
    expect(sprawdz(pole('n', 'nip'), '526-025-02-74')).toBeNull();
  });

  it('pole ukryte warunkiem nie jest walidowane, a requiredWhen działa z bieżących wartości', () => {
    const p = pole('id', 'text', {
      requiredWhen: warunek('eq', ['Nip'], 'rodzaj'),
      visibleWhen: warunek('ne', ['Brak'], 'rodzaj'),
    });
    expect(sprawdz(p, '', { rodzaj: 'Brak' })).toBeNull();
    expect(sprawdz(p, '', { rodzaj: 'Nip' })).toEqual({ required: true });
  });

  it('suma kontrolna NIP', () => {
    expect(czyPoprawnyNip('5260250274')).toBe(true);
    expect(czyPoprawnyNip('5260250275')).toBe(false);
    expect(czyPoprawnyNip('abc')).toBe(false);
  });
});

describe('payload i spłaszczanie', () => {
  const pola = [
    pole('nazwa'),
    pole('adres.ulica'),
    pole('adres.miejscowosc'),
    pole('termin', 'integer'),
    pole('procent', 'decimal'),
    pole('kwota', 'money'),
    pole('nip', 'nip'),
    pole('dostawca', 'boolean'),
    pole('ukryte', 'text', { visibleWhen: warunek('eq', ['tak'], 'flaga') }),
  ];

  it('zagnieżdża ścieżki, normalizuje typy i pomija ukryte pola', () => {
    const payload = zbudujPayload(pola, {
      nazwa: ' ACME ',
      'adres.ulica': '',
      'adres.miejscowosc': 'Warszawa',
      termin: '14',
      procent: '1,67',
      kwota: '12,50',
      nip: '526-025-02-74',
      dostawca: true,
      ukryte: 'x',
      flaga: 'nie',
    });
    expect(payload).toEqual({
      nazwa: 'ACME',
      adres: { ulica: null, miejscowosc: 'Warszawa' },
      termin: 14,
      procent: '1.67',
      kwota: '12.50',
      nip: '5260250274',
      dostawca: true,
    });
  });

  it('puste zagnieżdżone obiekty (np. nieuzupełniony adres) stają się null', () => {
    const payload = zbudujPayload([pole('nazwa'), pole('adres.ulica'), pole('adres.miejscowosc')], {
      nazwa: 'A',
      'adres.ulica': '',
      'adres.miejscowosc': ' ',
    });
    expect(payload).toEqual({ nazwa: 'A', adres: null });
  });

  it('spłaszcza zasób do wartości formularza', () => {
    const wartosci = splaszcz({ nazwa: 'A', adres: { miejscowosc: 'W' }, dostawca: true }, pola);
    expect(wartosci['nazwa']).toBe('A');
    expect(wartosci['adres.miejscowosc']).toBe('W');
    expect(wartosci['adres.ulica']).toBe('');
    expect(wartosci['dostawca']).toBe(true);
  });
});

describe('mapowanie ProblemDetails', () => {
  const blad = (status: number, error: unknown) => new HttpErrorResponse({ status, error });

  it('errors → pola (wielkość liter i ostatni segment), reszta ogólne, traceId i kod', () => {
    const wynik = mapujProblem(
      blad(400, {
        code: 'kontrahent.niepoprawny',
        traceId: 'abc',
        errors: { nazwa: ['Wymagana.'], Miejscowosc: ['Brak.'], inne: ['Coś.'] },
      }),
      ['nazwa', 'adres.miejscowosc'],
    );
    expect(wynik.bledyPol).toEqual({ nazwa: ['Wymagana.'], 'adres.miejscowosc': ['Brak.'] });
    expect(wynik.bledyOgolne).toEqual(['Coś.']);
    expect(wynik.traceId).toBe('abc');
    expect(wynik.kod).toBe('kontrahent.niepoprawny');
  });

  it.each([[409], [412], [428]])('status %i → komunikat o konflikcie współbieżności', (status) => {
    expect(mapujProblem(blad(status, {}), []).komunikat).toContain('Odśwież');
  });

  it('403 i 429 mają osobne komunikaty; brak ciała nie wywala', () => {
    expect(mapujProblem(blad(403, null), []).komunikat).toContain('uprawnień');
    expect(mapujProblem(blad(429, null), []).komunikat).toContain('Zbyt wiele');
    expect(mapujProblem(new Error('x'), []).status).toBe(0);
  });
});
