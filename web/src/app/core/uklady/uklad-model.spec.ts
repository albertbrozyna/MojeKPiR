import { describe, expect, it } from 'vitest';
import {
  PoleKatalogu,
  cofnij,
  dodajSekcje,
  dodajZakladke,
  dopasujDoKatalogu,
  mozeCofnac,
  mozePonowic,
  nowaHistoria,
  ponow,
  przesunKolumne,
  przesunKolumneOJeden,
  przesunPole,
  przesunPoleOJeden,
  przesunPoleWgWidocznych,
  przesunSekcje,
  sekcjeWidoku,
  stylPola,
  ukladDomyslnyFormularza,
  ukladDomyslnyListy,
  usunSekcje,
  usunZakladke,
  ustawEtykietePola,
  ustawSekcje,
  ustawSzerokoscKolumny,
  ustawSzerokoscPola,
  ustawWidocznoscKolumny,
  ustawWidocznoscPola,
  zatwierdz,
  zmienSzerokoscPola,
} from './uklad-model';

const META = [
  { name: 'a', label: 'A', section: 'Dane', order: 10 },
  { name: 'b', label: 'B', section: 'Dane', order: 20 },
  { name: 'c', label: 'C', section: 'Adres', order: 30 },
  { name: 'd', label: 'D', section: null, order: 40 },
];
const KATALOG: PoleKatalogu[] = META.map((m) => ({
  klucz: m.name,
  etykieta: m.label,
  typ: 'text',
  wymagane: m.name === 'a',
  moznaUkryc: m.name !== 'a',
  sortowalne: false,
  wlasne: false,
}));

const klucze = (u: ReturnType<typeof ukladDomyslnyFormularza>, sekcja: string) =>
  sekcjeWidoku(u, false)
    .find((s) => s.sekcja.id === sekcja)!
    .pola.map((p) => p.klucz);

describe('uklad domyslny', () => {
  it('buduje sekcje z metadanych w kolejnosci order', () => {
    const u = ukladDomyslnyFormularza(META);
    expect(u.sekcje.map((s) => s.etykieta)).toEqual(['Dane', 'Adres', null]);
    expect(klucze(u, 'dane')).toEqual(['a', 'b']);
    expect(klucze(u, 'adres')).toEqual(['c']);
  });

  it('lista: kolumny wg order', () => {
    const u = ukladDomyslnyListy([
      { name: 'x', order: 2 },
      { name: 'y', order: 1 },
    ]);
    expect(u.kolumny.map((k) => k.klucz)).toEqual(['y', 'x']);
  });
});

describe('przenoszenie pol', () => {
  it('w obrebie sekcji', () => {
    const u = przesunPole(ukladDomyslnyFormularza(META), 'a', 'dane', 1);
    expect(klucze(u, 'dane')).toEqual(['b', 'a']);
  });

  it('miedzy sekcjami', () => {
    const u = przesunPole(ukladDomyslnyFormularza(META), 'b', 'adres', 0);
    expect(klucze(u, 'dane')).toEqual(['a']);
    expect(klucze(u, 'adres')).toEqual(['b', 'c']);
    expect(u.pola.find((p) => p.klucz === 'b')!.sekcja).toBe('adres');
  });

  it('nieznane pole lub sekcja nie zmieniaja modelu', () => {
    const u = ukladDomyslnyFormularza(META);
    expect(przesunPole(u, 'zzz', 'dane', 0)).toBe(u);
    expect(przesunPole(u, 'a', 'brak', 0)).toBe(u);
  });

  it('o jeden: w gore/w dol oraz przejscie do sasiedniej sekcji', () => {
    let u = ukladDomyslnyFormularza(META);
    u = przesunPoleOJeden(u, 'a', 1);
    expect(klucze(u, 'dane')).toEqual(['b', 'a']);
    u = przesunPoleOJeden(u, 'a', 1);
    expect(klucze(u, 'adres')).toEqual(['a', 'c']);
    u = przesunPoleOJeden(u, 'a', -1);
    expect(klucze(u, 'dane')).toEqual(['b', 'a']);
    // Brzeg formularza: bez zmian.
    const pierwszy = ukladDomyslnyFormularza(META);
    expect(przesunPoleOJeden(pierwszy, 'a', -1)).toBe(pierwszy);
  });

  it('pomija ukryte pola przy przesuwaniu o jeden', () => {
    let u = ukladDomyslnyFormularza(META);
    u = ustawWidocznoscPola(u, 'b', false, KATALOG);
    u = przesunPoleOJeden(u, 'a', 1);
    expect(klucze(u, 'adres')).toEqual(['a', 'c']);
  });
});

describe('przenoszenie wg widocznych', () => {
  it('uwzglednia ukryte pola przy przeliczaniu indeksu', () => {
    let u = ukladDomyslnyFormularza(META);
    u = ustawWidocznoscPola(u, 'b', false, KATALOG);
    u = przesunPole(u, 'c', 'dane', 2);
    // Widoczne w sekcji: a, c; wstawienie 'c' przed 'a' (indeks widoczny 0).
    u = przesunPoleWgWidocznych(u, 'c', 'dane', 0);
    expect(klucze(u, 'dane')).toEqual(['c', 'a', 'b']);
    u = przesunPoleWgWidocznych(u, 'c', 'dane', 5);
    expect(klucze(u, 'dane').at(-1)).toBe('c');
  });
});

describe('szerokosc, widocznosc, etykiety', () => {
  it('ogranicza szerokosc do 1-12', () => {
    let u = ukladDomyslnyFormularza(META);
    u = ustawSzerokoscPola(u, 'a', 99);
    expect(u.pola.find((p) => p.klucz === 'a')!.szerokosc).toBe(12);
    u = ustawSzerokoscPola(u, 'a', 0);
    expect(u.pola.find((p) => p.klucz === 'a')!.szerokosc).toBe(1);
    u = ustawSzerokoscPola(u, 'a', 6);
    u = zmienSzerokoscPola(u, 'a', -2);
    expect(u.pola.find((p) => p.klucz === 'a')!.szerokosc).toBe(4);
    u = ustawSzerokoscPola(u, 'a', null);
    expect(u.pola.find((p) => p.klucz === 'a')!.szerokosc).toBeNull();
  });

  it('nie pozwala ukryc pola wymaganego', () => {
    const u = ukladDomyslnyFormularza(META);
    expect(ustawWidocznoscPola(u, 'a', false, KATALOG)).toBe(u);
    const ukryte = ustawWidocznoscPola(u, 'b', false, KATALOG);
    expect(ukryte.pola.find((p) => p.klucz === 'b')!.widoczne).toBe(false);
    expect(sekcjeWidoku(ukryte, true)[0]!.pola.map((p) => p.klucz)).toEqual(['a']);
    expect(ustawWidocznoscPola(ukryte, 'b', true, KATALOG).pola.find((p) => p.klucz === 'b')!.widoczne).toBe(true);
  });

  it('etykieta: przycina, pusta = brak nadpisania', () => {
    let u = ustawEtykietePola(ukladDomyslnyFormularza(META), 'a', '  Nowa  ');
    expect(u.pola.find((p) => p.klucz === 'a')!.etykieta).toBe('Nowa');
    u = ustawEtykietePola(u, 'a', '   ');
    expect(u.pola.find((p) => p.klucz === 'a')!.etykieta).toBeNull();
  });
});

describe('sekcje i zakladki', () => {
  it('dodaje sekcje z unikalnym id i usuwa z przeniesieniem pol', () => {
    let u = dodajSekcje(ukladDomyslnyFormularza(META), 'Dane');
    expect(new Set(u.sekcje.map((s) => s.id)).size).toBe(u.sekcje.length);
    u = usunSekcje(u, 'adres');
    expect(u.sekcje.some((s) => s.id === 'adres')).toBe(false);
    expect(u.pola.every((p) => u.sekcje.some((s) => s.id === p.sekcja))).toBe(true);
  });

  it('nie usuwa ostatniej sekcji', () => {
    const u = { ...ukladDomyslnyFormularza(META.slice(0, 1)) };
    expect(usunSekcje(u, u.sekcje[0]!.id)).toBe(u);
  });

  it('zmienia kolejnosc sekcji i ogranicza liczbe kolumn', () => {
    let u = przesunSekcje(ukladDomyslnyFormularza(META), 'dane', 1);
    expect(sekcjeWidoku(u, false).map((s) => s.sekcja.id)).toEqual(['adres', 'dane', 'glowna']);
    u = ustawSekcje(u, 'dane', { kolumny: 40 });
    expect(u.sekcje.find((s) => s.id === 'dane')!.kolumny).toBe(12);
  });

  it('zakladki: dodanie i usuniecie odpina sekcje', () => {
    let u = dodajZakladke(ukladDomyslnyFormularza(META), 'Księgowość');
    const id = u.zakladki[0]!.id;
    u = ustawSekcje(u, 'dane', { zakladka: id });
    u = usunZakladke(u, id);
    expect(u.zakladki).toEqual([]);
    expect(u.sekcje.find((s) => s.id === 'dane')!.zakladka).toBeNull();
  });
});

describe('kolumny listy', () => {
  const baza = ukladDomyslnyListy([
    { name: 'a', order: 1 },
    { name: 'b', order: 2 },
    { name: 'c', order: 3 },
  ]);

  it('przesuwa kolumny', () => {
    expect(przesunKolumne(baza, 'c', 0).kolumny.sort((x, y) => x.kolejnosc - y.kolejnosc).map((k) => k.klucz)).toEqual(['c', 'a', 'b']);
    expect(przesunKolumneOJeden(baza, 'a', 1).kolumny.sort((x, y) => x.kolejnosc - y.kolejnosc).map((k) => k.klucz)).toEqual(['b', 'a', 'c']);
  });

  it('pilnuje co najmniej jednej widocznej kolumny i zakresu szerokosci', () => {
    let u = ustawWidocznoscKolumny(baza, 'a', false);
    u = ustawWidocznoscKolumny(u, 'b', false);
    expect(ustawWidocznoscKolumny(u, 'c', false)).toBe(u);
    expect(ustawSzerokoscKolumny(baza, 'a', 5).kolumny[0]!.szerokosc).toBe(40);
    expect(ustawSzerokoscKolumny(baza, 'a', 5000).kolumny[0]!.szerokosc).toBe(800);
  });
});

describe('dopasowanie do katalogu', () => {
  it('usuwa nieznane i dopisuje nowe pola na koncu', () => {
    const u = ukladDomyslnyFormularza(META);
    const wynik = dopasujDoKatalogu(
      { ...u, pola: [...u.pola, { ...u.pola[0]!, klucz: 'stare' }] },
      [...KATALOG, { klucz: 'polaWlasne.x', etykieta: 'X', typ: 'text', wymagane: false, moznaUkryc: true, sortowalne: false, wlasne: true }],
      false,
    );
    expect(wynik.pola.some((p) => p.klucz === 'stare')).toBe(false);
    expect(wynik.pola.at(-1)!.klucz).toBe('polaWlasne.x');
  });
});

describe('stylPola', () => {
  it('auto-flow z rozpietoscia oraz jawne umiejscowienie', () => {
    expect(stylPola({ kolumna: null, wiersz: null, szerokosc: 6 }, 12)).toEqual({ 'grid-column': 'span 6' });
    expect(stylPola({ kolumna: null, wiersz: null, szerokosc: null }, 12)).toEqual({ 'grid-column': 'span 12' });
    expect(stylPola({ kolumna: 7, wiersz: 2, szerokosc: 6 }, 12)).toEqual({ 'grid-column': '7 / span 6', 'grid-row': '2' });
    expect(stylPola({ kolumna: 12, wiersz: null, szerokosc: 4 }, 12)['grid-column']).toBe('9 / span 4');
    expect(stylPola({ kolumna: null, wiersz: null, szerokosc: 12 }, 2)['grid-column']).toBe('span 2');
  });
});

describe('cofanie i ponawianie', () => {
  it('cofa, ponawia i czysci przyszlosc po nowej zmianie', () => {
    let h = nowaHistoria(1);
    h = zatwierdz(h, 2);
    h = zatwierdz(h, 3);
    expect(mozeCofnac(h)).toBe(true);
    h = cofnij(h);
    expect(h.teraz).toBe(2);
    expect(mozePonowic(h)).toBe(true);
    h = ponow(h);
    expect(h.teraz).toBe(3);
    h = cofnij(cofnij(h));
    h = zatwierdz(h, 9);
    expect(mozePonowic(h)).toBe(false);
    expect(h.teraz).toBe(9);
  });

  it('brak zmiany nie zasmieca historii; granice sa bezpieczne', () => {
    const h = nowaHistoria({ a: 1 });
    expect(zatwierdz(h, { a: 1 })).toBe(h);
    expect(cofnij(h)).toBe(h);
    expect(ponow(h)).toBe(h);
  });
});
