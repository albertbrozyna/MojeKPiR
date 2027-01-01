import { odczytajFiltry, zapiszFiltry, zapomnijFiltryKarty } from './filtry-list';

const FILTRY = [
  { name: 'q', type: 'text' },
  { name: 'rok', type: 'integer' },
];

describe('zapamiętane filtry list', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  it('wpisany tekst pamięta tylko karta, a wybory zostają w przeglądarce', () => {
    zapiszFiltry('faktury', FILTRY, { q: 'Kowalski', rok: 2026 });
    expect(odczytajFiltry('faktury', FILTRY)).toEqual({ q: 'Kowalski', rok: 2026 });
    expect(Object.values(localStorage).join()).not.toContain('Kowalski');

    zapomnijFiltryKarty();
    expect(sessionStorage.length).toBe(0);
    expect(odczytajFiltry('faktury', FILTRY)).toEqual({ rok: 2026 });
  });

  it('usuwa tekst zapisany przez wcześniejszą wersję i znosi uszkodzony wpis', () => {
    localStorage.setItem('mkp.lista.faktury', '{"q":"Kowalski"}');
    expect(odczytajFiltry('faktury', FILTRY)).toEqual({});
    expect(localStorage.length).toBe(0);
    sessionStorage.setItem('mkp.lista.faktury', '{');
    expect(odczytajFiltry('faktury', FILTRY)).toEqual({});
  });
});
