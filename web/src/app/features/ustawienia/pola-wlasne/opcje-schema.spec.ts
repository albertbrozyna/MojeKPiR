import { deskryptory, opcjeZeStanu, pustyWiersz, stanZOpcji } from './opcje-schema';

const SCHEMAT_SLOWNIKA = {
  type: 'object',
  required: ['wartosci'],
  properties: {
    wartosci: {
      type: 'array',
      items: {
        type: 'object',
        required: ['wartosc', 'etykieta'],
        properties: {
          wartosc: { type: 'string', maxLength: 64 },
          etykieta: { type: 'string', maxLength: 100 },
        },
      },
    },
    minItems: { type: 'integer', minimum: 1 },
  },
};

describe('opcje-schema', () => {
  it('buduje deskryptory ze schematu (rodzaje, wymagalność, kolumny, limity)', () => {
    const d = deskryptory(SCHEMAT_SLOWNIKA);
    expect(d.map((x) => [x.nazwa, x.rodzaj, x.wymagane])).toEqual([
      ['wartosci', 'listaObiektow', true],
      ['minItems', 'calkowita', false],
    ]);
    expect(d[0]?.kolumny.map((k) => k.nazwa)).toEqual(['wartosc', 'etykieta']);
    expect(d[1]?.min).toBe(1);
    expect(d[0]?.etykieta).toBe('Pozycje słownika');
  });

  it('pomija nieobsługiwane i puste schematy', () => {
    expect(deskryptory(null)).toEqual([]);
    expect(deskryptory({ properties: { x: { type: 'object' } } })).toEqual([]);
  });

  it('round-trip: stan z opcji i opcje ze stanu (listy, liczby, puste pomijane)', () => {
    const d = deskryptory(SCHEMAT_SLOWNIKA);
    const opcje = { wartosci: [{ wartosc: 'a', etykieta: 'A' }], minItems: 2 };
    const stan = stanZOpcji(d, opcje);
    expect(stan['minItems']).toBe('2');
    expect(opcjeZeStanu(d, stan)).toEqual(opcje);
    expect(opcjeZeStanu(d, stanZOpcji(d, null))).toBeNull();
    expect(pustyWiersz(d[0]!.kolumny)).toEqual({ wartosc: '', etykieta: '' });
  });

  it('lista tekstów (waluty) jako tekst po przecinku, flaga logiczna', () => {
    const d = deskryptory({
      properties: {
        waluty: { type: 'array', items: { type: 'string' } },
        min: { type: 'number' },
        flaga: { type: 'boolean' },
      },
    });
    const stan = stanZOpcji(d, { waluty: ['PLN', 'EUR'], min: 1.5, flaga: true });
    expect(stan['waluty']).toBe('PLN, EUR');
    expect(opcjeZeStanu(d, stan)).toEqual({ waluty: ['PLN', 'EUR'], min: 1.5, flaga: true });
    expect(opcjeZeStanu(d, { waluty: ' ,', min: '', flaga: false })).toBeNull();
  });
});
