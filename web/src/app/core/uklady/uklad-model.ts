/**
 * Model układu interfejsu (ADR-062) i czyste funkcje edytora układu (przenoszenie, zmiana szerokości, ukrywanie, cofanie/ponawianie).
 * Brak zależności od Angulara — logika jest testowana jednostkowo, a komponenty tylko ją wywołują.
 */

export interface UkladZakladka {
  id: string;
  etykieta: string;
  kolejnosc: number;
}

export interface UkladSekcja {
  id: string;
  etykieta: string | null;
  zakladka: string | null;
  kolejnosc: number;
  /** Liczba kolumn siatki sekcji (1–12). */
  kolumny: number;
  zwinieta: boolean;
}

export type Wyrownanie = 'left' | 'center' | 'right';
export type PolozenieEtykiety = 'top' | 'left' | 'right' | 'bottom';

export interface UkladPole {
  klucz: string;
  widoczne: boolean;
  etykieta: string | null;
  kolejnosc: number;
  sekcja: string | null;
  wiersz: number | null;
  kolumna: number | null;
  /** Rozpiętość w kolumnach siatki (1–12); `null` = cała szerokość. */
  szerokosc: number | null;
  wyrownanie: Wyrownanie | null;
  polozenie: PolozenieEtykiety | null;
  tylkoDoOdczytu: boolean | null;
  podpowiedz: string | null;
}

export interface UkladKolumna {
  klucz: string;
  widoczna: boolean;
  etykieta: string | null;
  kolejnosc: number;
  szerokosc: number | null;
  wyrownanie: Wyrownanie | null;
}

export interface UkladSortowanie {
  klucz: string;
  kierunek: 'asc' | 'desc';
}

export interface UkladModel {
  wersjaSchematu: number;
  zakladki: UkladZakladka[];
  sekcje: UkladSekcja[];
  pola: UkladPole[];
  kolumny: UkladKolumna[];
  sortowanie: UkladSortowanie | null;
}

/** Układ zastosowany przez serwer (odpowiedź `metadane-*` i `uklady/rozwiaz`). */
export interface UkladZastosowany {
  id: string | null;
  zrodlo: 'uzytkownik' | 'firma' | 'domyslny';
  wersja: number | null;
  nazwa: string | null;
  uklad: UkladModel;
}

export interface PoleKatalogu {
  klucz: string;
  etykieta: string;
  typ: string;
  wymagane: boolean;
  moznaUkryc: boolean;
  sortowalne: boolean;
  wlasne: boolean;
}

export const MAKS_KOLUMN_SIATKI = 12;
export const ID_SEKCJI_DOMYSLNEJ = 'glowna';

export function pustyUklad(): UkladModel {
  return { wersjaSchematu: 1, zakladki: [], sekcje: [], pola: [], kolumny: [], sortowanie: null };
}

/** Uzupełnia brakujące pola odpowiedzi serwera (np. `null` zamiast tablicy), by reszta kodu mogła ufać kształtowi. */
export function normalizuj(u: Partial<UkladModel> | null | undefined): UkladModel {
  const p = pustyUklad();
  return {
    wersjaSchematu: u?.wersjaSchematu ?? p.wersjaSchematu,
    zakladki: [...(u?.zakladki ?? [])].map((z) => ({ ...z })),
    sekcje: [...(u?.sekcje ?? [])].map((s) => ({ ...s })),
    pola: [...(u?.pola ?? [])].map((x) => ({ ...x })),
    kolumny: [...(u?.kolumny ?? [])].map((x) => ({ ...x })),
    sortowanie: u?.sortowanie ?? null,
  };
}

function polePuste(klucz: string, kolejnosc: number, sekcja: string | null): UkladPole {
  return {
    klucz,
    widoczne: true,
    etykieta: null,
    kolejnosc,
    sekcja,
    wiersz: null,
    kolumna: null,
    szerokosc: null,
    wyrownanie: null,
    polozenie: null,
    tylkoDoOdczytu: null,
    podpowiedz: null,
  };
}

export interface PoleMeta {
  name: string;
  label: string;
  section: string | null;
  order: number;
}

function slug(tekst: string, uzyte: Set<string>): string {
  const baza =
    tekst
      .toLowerCase()
      .normalize('NFD')
      .replace(/[̀-ͯ]/g, '')
      .replace(/ł/g, 'l')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '')
      .slice(0, 24) || 'sekcja';
  let id = baza;
  for (let i = 2; uzyte.has(id); i++) {
    id = `${baza}-${i}`;
  }
  uzyte.add(id);
  return id;
}

/**
 * Układ domyślny z metadanych formularza: jedna sekcja na wartość `section` (kolejność pierwszego wystąpienia wg `order`),
 * pola w kolejności `order`, szerokość całkowita. Używany, gdy serwer nie zwrócił układu.
 */
export function ukladDomyslnyFormularza(pola: PoleMeta[]): UkladModel {
  const posortowane = [...pola].sort((a, b) => a.order - b.order || a.name.localeCompare(b.name));
  const uzyte = new Set<string>();
  const sekcje: UkladSekcja[] = [];
  const idSekcji = new Map<string, string>();
  for (const p of posortowane) {
    const nazwa = p.section ?? '';
    if (!idSekcji.has(nazwa)) {
      const id = nazwa === '' ? slug(ID_SEKCJI_DOMYSLNEJ, uzyte) : slug(nazwa, uzyte);
      idSekcji.set(nazwa, id);
      sekcje.push({
        id,
        etykieta: nazwa === '' ? null : nazwa,
        zakladka: null,
        kolejnosc: sekcje.length * 10,
        kolumny: MAKS_KOLUMN_SIATKI,
        zwinieta: false,
      });
    }
  }
  return {
    ...pustyUklad(),
    sekcje,
    pola: posortowane.map((p, i) => polePuste(p.name, i * 10, idSekcji.get(p.section ?? '') ?? null)),
  };
}

export interface KolumnaMeta {
  name: string;
  order: number;
}

export function ukladDomyslnyListy(kolumny: KolumnaMeta[]): UkladModel {
  return {
    ...pustyUklad(),
    kolumny: [...kolumny]
      .sort((a, b) => a.order - b.order || a.name.localeCompare(b.name))
      .map((k, i) => ({
        klucz: k.name,
        widoczna: true,
        etykieta: null,
        kolejnosc: i * 10,
        szerokosc: null,
        wyrownanie: null,
      })),
  };
}

/** Dopasowuje układ do katalogu: usuwa nieznane pola, dopisuje brakujące na końcu (jak serwer — `UkladOczyszczanie`). */
export function dopasujDoKatalogu(u: UkladModel, katalog: PoleKatalogu[], lista: boolean): UkladModel {
  const znane = new Set(katalog.map((k) => k.klucz));
  const wynik = normalizuj(u);
  if (lista) {
    wynik.kolumny = wynik.kolumny.filter((k) => znane.has(k.klucz));
    let max = Math.max(0, ...wynik.kolumny.map((k) => k.kolejnosc));
    for (const k of katalog.filter((x) => !wynik.kolumny.some((c) => c.klucz === x.klucz))) {
      max += 10;
      wynik.kolumny.push({ klucz: k.klucz, widoczna: true, etykieta: null, kolejnosc: max, szerokosc: null, wyrownanie: null });
    }
    return wynik;
  }
  wynik.pola = wynik.pola.filter((p) => znane.has(p.klucz));
  const pierwszaSekcja = wynik.sekcje[0]?.id ?? null;
  let max = Math.max(0, ...wynik.pola.map((p) => p.kolejnosc));
  for (const k of katalog.filter((x) => !wynik.pola.some((p) => p.klucz === x.klucz))) {
    max += 10;
    wynik.pola.push(polePuste(k.klucz, max, pierwszaSekcja));
  }
  return wynik;
}

// ---------- Widok formularza: sekcje z uporządkowanymi polami ----------

export interface SekcjaWidoku {
  sekcja: UkladSekcja;
  pola: UkladPole[];
}

/** Sekcje (wg `kolejnosc`) z widocznymi polami (wg `kolejnosc`); pola bez sekcji trafiają do pierwszej sekcji lub do sekcji syntetycznej. */
export function sekcjeWidoku(u: UkladModel, tylkoWidoczne: boolean): SekcjaWidoku[] {
  const sekcje = [...u.sekcje].sort((a, b) => a.kolejnosc - b.kolejnosc);
  const zapas: UkladSekcja = {
    id: ID_SEKCJI_DOMYSLNEJ,
    etykieta: null,
    zakladka: null,
    kolejnosc: -1,
    kolumny: MAKS_KOLUMN_SIATKI,
    zwinieta: false,
  };
  const wynik: SekcjaWidoku[] = sekcje.map((sekcja) => ({ sekcja, pola: [] }));
  let luzne: SekcjaWidoku | null = null;
  for (const p of [...u.pola].sort((a, b) => a.kolejnosc - b.kolejnosc || a.klucz.localeCompare(b.klucz))) {
    if (tylkoWidoczne && !p.widoczne) {
      continue;
    }
    const cel = wynik.find((s) => s.sekcja.id === p.sekcja) ?? wynik[0];
    if (cel) {
      cel.pola.push(p);
    } else {
      luzne ??= { sekcja: zapas, pola: [] };
      luzne.pola.push(p);
    }
  }
  return luzne ? [luzne] : wynik;
}

/** Styl CSS-grid dla pola: jawne umiejscowienie (kolumna/wiersz) albo auto-flow z rozpiętością. */
export function stylPola(p: Pick<UkladPole, 'kolumna' | 'wiersz' | 'szerokosc'>, kolumnySekcji: number): Record<string, string> {
  const rozpietosc = Math.min(Math.max(p.szerokosc ?? kolumnySekcji, 1), kolumnySekcji);
  const styl: Record<string, string> = {};
  if (p.kolumna !== null) {
    const start = Math.min(p.kolumna, Math.max(kolumnySekcji - rozpietosc + 1, 1));
    styl['grid-column'] = `${start} / span ${rozpietosc}`;
  } else {
    styl['grid-column'] = `span ${rozpietosc}`;
  }
  if (p.wiersz !== null) {
    styl['grid-row'] = String(p.wiersz);
  }
  return styl;
}

// ---------- Operacje edytora (czyste: zwracają nowy model) ----------

function przenumeruj(pola: UkladPole[]): UkladPole[] {
  return pola.map((p, i) => (p.kolejnosc === i * 10 ? p : { ...p, kolejnosc: i * 10 }));
}

/** Składa płaską listę pól z kolejności sekcji i list pól w sekcjach (zachowuje pola ukryte na końcu własnej sekcji). */
function zloz(u: UkladModel, wgSekcji: Map<string, UkladPole[]>, bezSekcji: UkladPole[]): UkladModel {
  const wynik: UkladPole[] = [];
  for (const s of [...u.sekcje].sort((a, b) => a.kolejnosc - b.kolejnosc)) {
    for (const p of wgSekcji.get(s.id) ?? []) {
      wynik.push({ ...p, sekcja: s.id });
    }
  }
  wynik.push(...bezSekcji);
  return { ...u, pola: przenumeruj(wynik) };
}

function rozloz(u: UkladModel): { wgSekcji: Map<string, UkladPole[]>; bezSekcji: UkladPole[] } {
  const wgSekcji = new Map<string, UkladPole[]>();
  for (const s of u.sekcje) {
    wgSekcji.set(s.id, []);
  }
  const bezSekcji: UkladPole[] = [];
  for (const p of [...u.pola].sort((a, b) => a.kolejnosc - b.kolejnosc)) {
    const lista = p.sekcja !== null ? wgSekcji.get(p.sekcja) : undefined;
    if (lista) {
      lista.push(p);
    } else {
      bezSekcji.push(p);
    }
  }
  return { wgSekcji, bezSekcji };
}

/**
 * Przenosi pole do sekcji `doSekcji` na pozycję `indeks` (liczoną wśród WSZYSTKICH pól sekcji, także ukrytych) — działa
 * w obrębie sekcji i między sekcjami. Nieznane pole/sekcja → bez zmiany.
 */
export function przesunPole(u: UkladModel, klucz: string, doSekcji: string, indeks: number): UkladModel {
  const { wgSekcji, bezSekcji } = rozloz(u);
  const cel = wgSekcji.get(doSekcji);
  const pole = u.pola.find((p) => p.klucz === klucz);
  if (!cel || !pole) {
    return u;
  }
  for (const lista of wgSekcji.values()) {
    const i = lista.findIndex((p) => p.klucz === klucz);
    if (i >= 0) {
      lista.splice(i, 1);
    }
  }
  const bi = bezSekcji.findIndex((p) => p.klucz === klucz);
  if (bi >= 0) {
    bezSekcji.splice(bi, 1);
  }
  cel.splice(Math.min(Math.max(indeks, 0), cel.length), 0, { ...pole, sekcja: doSekcji });
  return zloz(u, wgSekcji, bezSekcji);
}

/** Przesuwa pole o `kierunek` (−1 w górę, +1 w dół) wśród widocznych pól sekcji; na brzegu sekcji przechodzi do sąsiedniej sekcji. */
export function przesunPoleOJeden(u: UkladModel, klucz: string, kierunek: -1 | 1): UkladModel {
  const widok = sekcjeWidoku(u, true);
  const si = widok.findIndex((s) => s.pola.some((p) => p.klucz === klucz));
  if (si < 0) {
    return u;
  }
  const biezaca = widok[si];
  if (!biezaca) {
    return u;
  }
  const lista = biezaca.pola;
  const i = lista.findIndex((p) => p.klucz === klucz);
  const sasiad = lista[i + kierunek];
  if (sasiad) {
    const pelna = [...u.pola].filter((p) => p.sekcja === biezaca.sekcja.id).sort((a, b) => a.kolejnosc - b.kolejnosc);
    return przesunPole(u, klucz, biezaca.sekcja.id, pelna.findIndex((p) => p.klucz === sasiad.klucz));
  }
  const sasiedniaSekcja = widok[si + kierunek];
  if (!sasiedniaSekcja) {
    return u;
  }
  return przesunPole(u, klucz, sasiedniaSekcja.sekcja.id, kierunek === -1 ? Number.MAX_SAFE_INTEGER : 0);
}

function zmienPole(u: UkladModel, klucz: string, zmiana: (p: UkladPole) => UkladPole): UkladModel {
  if (!u.pola.some((p) => p.klucz === klucz)) {
    return u;
  }
  return { ...u, pola: u.pola.map((p) => (p.klucz === klucz ? zmiana(p) : p)) };
}

export function ustawSzerokoscPola(u: UkladModel, klucz: string, szerokosc: number | null): UkladModel {
  const wartosc = szerokosc === null ? null : Math.min(Math.max(Math.round(szerokosc), 1), MAKS_KOLUMN_SIATKI);
  return zmienPole(u, klucz, (p) => ({ ...p, szerokosc: wartosc }));
}

/** Zmienia szerokość o `delta` kolumn (np. ←/→ z Shift); `null` traktowane jako pełna szerokość. */
export function zmienSzerokoscPola(u: UkladModel, klucz: string, delta: number): UkladModel {
  const pole = u.pola.find((p) => p.klucz === klucz);
  return pole ? ustawSzerokoscPola(u, klucz, (pole.szerokosc ?? MAKS_KOLUMN_SIATKI) + delta) : u;
}

export function ustawWidocznoscPola(u: UkladModel, klucz: string, widoczne: boolean, katalog: PoleKatalogu[]): UkladModel {
  if (!widoczne && katalog.find((k) => k.klucz === klucz)?.moznaUkryc === false) {
    return u;
  }
  return zmienPole(u, klucz, (p) => ({ ...p, widoczne }));
}

export function ustawEtykietePola(u: UkladModel, klucz: string, etykieta: string | null): UkladModel {
  const czysta = etykieta?.trim() ?? '';
  return zmienPole(u, klucz, (p) => ({ ...p, etykieta: czysta === '' ? null : czysta }));
}

export function ustawWlasciwosciPola(
  u: UkladModel,
  klucz: string,
  zmiany: Partial<Pick<UkladPole, 'wyrownanie' | 'polozenie' | 'tylkoDoOdczytu' | 'podpowiedz'>>,
): UkladModel {
  return zmienPole(u, klucz, (p) => ({ ...p, ...zmiany }));
}

export function dodajSekcje(u: UkladModel, etykieta: string): UkladModel {
  const uzyte = new Set(u.sekcje.map((s) => s.id));
  const id = slug(etykieta, uzyte);
  const max = Math.max(-10, ...u.sekcje.map((s) => s.kolejnosc));
  return {
    ...u,
    sekcje: [...u.sekcje, { id, etykieta: etykieta.trim() || null, zakladka: null, kolejnosc: max + 10, kolumny: MAKS_KOLUMN_SIATKI, zwinieta: false }],
  };
}

/** Usuwa sekcję; jej pola wracają do pierwszej pozostałej sekcji. Ostatniej sekcji nie można usunąć. */
export function usunSekcje(u: UkladModel, id: string): UkladModel {
  if (u.sekcje.length <= 1 || !u.sekcje.some((s) => s.id === id)) {
    return u;
  }
  const pozostale = u.sekcje.filter((s) => s.id !== id);
  const cel = [...pozostale].sort((a, b) => a.kolejnosc - b.kolejnosc)[0]?.id ?? null;
  return { ...u, sekcje: pozostale, pola: u.pola.map((p) => (p.sekcja === id ? { ...p, sekcja: cel } : p)) };
}

export function ustawSekcje(u: UkladModel, id: string, zmiany: Partial<Pick<UkladSekcja, 'etykieta' | 'kolumny' | 'zakladka' | 'zwinieta'>>): UkladModel {
  return {
    ...u,
    sekcje: u.sekcje.map((s) =>
      s.id === id
        ? { ...s, ...zmiany, kolumny: Math.min(Math.max(zmiany.kolumny ?? s.kolumny, 1), MAKS_KOLUMN_SIATKI) }
        : s,
    ),
  };
}

export function przesunSekcje(u: UkladModel, id: string, kierunek: -1 | 1): UkladModel {
  const posortowane = [...u.sekcje].sort((a, b) => a.kolejnosc - b.kolejnosc);
  const i = posortowane.findIndex((s) => s.id === id);
  const j = i + kierunek;
  if (i < 0 || j < 0 || j >= posortowane.length) {
    return u;
  }
  const a = posortowane[i];
  const b = posortowane[j];
  if (!a || !b) {
    return u;
  }
  posortowane[i] = b;
  posortowane[j] = a;
  return { ...u, sekcje: posortowane.map((s, k) => ({ ...s, kolejnosc: k * 10 })) };
}

export function dodajZakladke(u: UkladModel, etykieta: string): UkladModel {
  const uzyte = new Set(u.zakladki.map((z) => z.id));
  const id = slug(etykieta, uzyte);
  const max = Math.max(-10, ...u.zakladki.map((z) => z.kolejnosc));
  return { ...u, zakladki: [...u.zakladki, { id, etykieta: etykieta.trim() || id, kolejnosc: max + 10 }] };
}

/** Usuwa zakładkę; jej sekcje wracają na poziom główny (bez zakładki). */
export function usunZakladke(u: UkladModel, id: string): UkladModel {
  return { ...u, zakladki: u.zakladki.filter((z) => z.id !== id), sekcje: u.sekcje.map((s) => (s.zakladka === id ? { ...s, zakladka: null } : s)) };
}

// ---------- Operacje na kolumnach listy ----------

function przenumerujKolumny(k: UkladKolumna[]): UkladKolumna[] {
  return k.map((c, i) => ({ ...c, kolejnosc: i * 10 }));
}

export function przesunKolumne(u: UkladModel, klucz: string, doIndeksu: number): UkladModel {
  const posortowane = [...u.kolumny].sort((a, b) => a.kolejnosc - b.kolejnosc);
  const i = posortowane.findIndex((c) => c.klucz === klucz);
  if (i < 0) {
    return u;
  }
  const [kolumna] = posortowane.splice(i, 1);
  if (!kolumna) {
    return u;
  }
  posortowane.splice(Math.min(Math.max(doIndeksu, 0), posortowane.length), 0, kolumna);
  return { ...u, kolumny: przenumerujKolumny(posortowane) };
}

export function przesunKolumneOJeden(u: UkladModel, klucz: string, kierunek: -1 | 1): UkladModel {
  const posortowane = [...u.kolumny].sort((a, b) => a.kolejnosc - b.kolejnosc);
  const i = posortowane.findIndex((c) => c.klucz === klucz);
  return i < 0 ? u : przesunKolumne(u, klucz, i + kierunek);
}

export function ustawWidocznoscKolumny(u: UkladModel, klucz: string, widoczna: boolean): UkladModel {
  const kolumny = u.kolumny.map((c) => (c.klucz === klucz ? { ...c, widoczna } : c));
  // Co najmniej jedna kolumna musi pozostać widoczna (reguła serwera).
  return kolumny.some((c) => c.widoczna) ? { ...u, kolumny } : u;
}

export function ustawSzerokoscKolumny(u: UkladModel, klucz: string, szerokosc: number | null): UkladModel {
  const wartosc = szerokosc === null ? null : Math.min(Math.max(Math.round(szerokosc), 40), 800);
  return { ...u, kolumny: u.kolumny.map((c) => (c.klucz === klucz ? { ...c, szerokosc: wartosc } : c)) };
}

export function ustawWlasciwosciKolumny(u: UkladModel, klucz: string, zmiany: Partial<Pick<UkladKolumna, 'etykieta' | 'wyrownanie'>>): UkladModel {
  return { ...u, kolumny: u.kolumny.map((c) => (c.klucz === klucz ? { ...c, ...zmiany } : c)) };
}

// ---------- Cofanie / ponawianie ----------

export interface Historia<T> {
  przeszlosc: T[];
  teraz: T;
  przyszlosc: T[];
}

const MAKS_HISTORII = 100;

export function nowaHistoria<T>(poczatkowy: T): Historia<T> {
  return { przeszlosc: [], teraz: poczatkowy, przyszlosc: [] };
}

/** Zatwierdza zmianę; brak zmiany (ta sama referencja lub równy JSON) nie zaśmieca historii. */
export function zatwierdz<T>(h: Historia<T>, nowy: T): Historia<T> {
  if (nowy === h.teraz || JSON.stringify(nowy) === JSON.stringify(h.teraz)) {
    return h;
  }
  return { przeszlosc: [...h.przeszlosc, h.teraz].slice(-MAKS_HISTORII), teraz: nowy, przyszlosc: [] };
}

export function cofnij<T>(h: Historia<T>): Historia<T> {
  const poprzedni = h.przeszlosc.at(-1);
  return poprzedni === undefined
    ? h
    : { przeszlosc: h.przeszlosc.slice(0, -1), teraz: poprzedni, przyszlosc: [h.teraz, ...h.przyszlosc] };
}

export function ponow<T>(h: Historia<T>): Historia<T> {
  const [nastepny, ...reszta] = h.przyszlosc;
  return nastepny === undefined ? h : { przeszlosc: [...h.przeszlosc, h.teraz], teraz: nastepny, przyszlosc: reszta };
}

export const mozeCofnac = <T>(h: Historia<T>): boolean => h.przeszlosc.length > 0;
export const mozePonowic = <T>(h: Historia<T>): boolean => h.przyszlosc.length > 0;

/**
 * Przenosi pole do sekcji na pozycję liczoną wśród WIDOCZNYCH pól tej sekcji (tak jak widzi ją użytkownik przy przeciąganiu);
 * pozycja jest przeliczana na indeks wśród wszystkich pól (ukryte zostają na swoich miejscach).
 */
export function przesunPoleWgWidocznych(u: UkladModel, klucz: string, doSekcji: string, indeksWidoczny: number): UkladModel {
  const widok = sekcjeWidoku(u, true).find((s) => s.sekcja.id === doSekcji);
  if (!widok) {
    return u;
  }
  const bez = widok.pola.filter((p) => p.klucz !== klucz);
  const odniesienie = bez[Math.min(Math.max(indeksWidoczny, 0), bez.length)];
  const pelna = u.pola.filter((p) => p.sekcja === doSekcji && p.klucz !== klucz).sort((a, b) => a.kolejnosc - b.kolejnosc);
  const indeks = odniesienie ? pelna.findIndex((p) => p.klucz === odniesienie.klucz) : pelna.length;
  return przesunPole(u, klucz, doSekcji, indeks);
}
