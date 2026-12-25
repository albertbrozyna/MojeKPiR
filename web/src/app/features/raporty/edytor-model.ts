import {
  DaneRaportu,
  DefinicjaRaportu,
  FiltrDefinicji,
  KolumnaDefinicji,
  OperatorFiltra,
  Teksty,
  ZrodloRaportu,
} from '../../core/raporty/raporty-wlasne.service';

/** Kolumna w edytorze: stały `id`, żeby sortowanie trafiało we właściwą kolumnę po zmianie kolejności. */
export interface KolumnaEdytora {
  id: number;
  pole: string;
  funkcja: string;
  przedzial: string;
  pl: string;
  en: string;
  inne: Teksty;
}
export interface FiltrEdytora {
  id: number;
  pole: string;
  operator: string;
  wartosci: string[];
  pytaj: boolean;
  pl: string;
  en: string;
  inne: Teksty;
}
export interface SortowanieEdytora {
  id: number;
  kolumna: number;
  malejaco: boolean;
}
export interface StanEdytora {
  nazwaPl: string;
  nazwaEn: string;
  opisPl: string;
  opisEn: string;
  zrodlo: string;
  okres: string;
  podsumowanie: boolean;
  wykres: boolean;
  kolumny: KolumnaEdytora[];
  filtry: FiltrEdytora[];
  sortowanie: SortowanieEdytora[];
  /** Teksty w językach, których edytor nie pokazuje — wracają do zapisu bez zmian. */
  inne: { nazwa: Teksty; opis: Teksty };
}

let licznik = 0;
export const nowyId = () => ++licznik;

export const pustyStan = (): StanEdytora => ({
  nazwaPl: '',
  nazwaEn: '',
  opisPl: '',
  opisEn: '',
  zrodlo: '',
  okres: '',
  podsumowanie: true,
  wykres: false,
  kolumny: [],
  filtry: [],
  sortowanie: [],
  inne: { nazwa: {}, opis: {} },
});

export function teksty(pl: string, en: string, inne: Teksty = {}): Teksty {
  const wynik: Teksty = { ...inne };
  if (pl.trim()) {
    wynik['pl'] = pl.trim();
  }
  if (en.trim()) {
    wynik['en'] = en.trim();
  }
  return wynik;
}

function inne(t: Teksty | null | undefined): Teksty {
  return Object.fromEntries(Object.entries(t ?? {}).filter(([j]) => j !== 'pl' && j !== 'en'));
}

export function zDanych(dane: DaneRaportu): StanEdytora {
  const d = dane.definicja;
  const kolumny = d.kolumny.map((k) => ({
    id: nowyId(),
    pole: k.pole,
    funkcja: k.funkcja ?? '',
    przedzial: k.przedzial ?? '',
    pl: k.etykieta?.['pl'] ?? '',
    en: k.etykieta?.['en'] ?? '',
    inne: inne(k.etykieta),
  }));
  return {
    nazwaPl: dane.nazwa['pl'] ?? '',
    nazwaEn: dane.nazwa['en'] ?? '',
    opisPl: dane.opis['pl'] ?? '',
    opisEn: dane.opis['en'] ?? '',
    zrodlo: d.zrodlo,
    okres: d.okres ?? '',
    podsumowanie: d.podsumowanie ?? true,
    wykres: d.wykres ?? false,
    kolumny,
    filtry: (d.filtry ?? []).map((f) => ({
      id: nowyId(),
      pole: f.pole,
      operator: f.operator,
      wartosci: [...(f.wartosci ?? [])],
      pytaj: f.pytaj ?? false,
      pl: f.etykieta?.['pl'] ?? '',
      en: f.etykieta?.['en'] ?? '',
      inne: inne(f.etykieta),
    })),
    sortowanie: (d.sortowanie ?? []).flatMap((s) => {
      const kolumna = kolumny[s.kolumna];
      return kolumna ? [{ id: nowyId(), kolumna: kolumna.id, malejaco: s.malejaco ?? false }] : [];
    }),
    inne: { nazwa: inne(dane.nazwa), opis: inne(dane.opis) },
  };
}

export function doDanych(s: StanEdytora): DaneRaportu {
  const kolumny = s.kolumny.map((k): KolumnaDefinicji => {
    const etykieta = teksty(k.pl, k.en, k.inne);
    return {
      pole: k.pole,
      ...(k.funkcja ? { funkcja: k.funkcja } : {}),
      ...(k.przedzial ? { przedzial: k.przedzial } : {}),
      ...(Object.keys(etykieta).length > 0 ? { etykieta } : {}),
    };
  });
  const filtry = s.filtry.map((f): FiltrDefinicji => {
    const etykieta = teksty(f.pl, f.en, f.inne);
    const wartosci = f.wartosci.map((w) => w.trim());
    return {
      pole: f.pole,
      operator: f.operator,
      wartosci: wartosci.every((w) => w === '') ? [] : wartosci,
      pytaj: f.pytaj,
      ...(Object.keys(etykieta).length > 0 ? { etykieta } : {}),
    };
  });
  const definicja: DefinicjaRaportu = {
    zrodlo: s.zrodlo,
    kolumny,
    filtry,
    sortowanie: s.sortowanie.flatMap((x) => {
      const kolumna = s.kolumny.findIndex((k) => k.id === x.kolumna);
      return kolumna >= 0 ? [{ kolumna, malejaco: x.malejaco }] : [];
    }),
    ...(s.okres ? { okres: s.okres } : {}),
    podsumowanie: s.podsumowanie,
    wykres: s.wykres,
  };
  return {
    nazwa: teksty(s.nazwaPl, s.nazwaEn, s.inne.nazwa),
    opis: teksty(s.opisPl, s.opisEn, s.inne.opis),
    definicja,
  };
}

/** Kolumna dla pola; kwota w walucie dokumentu dostaje też kolumnę waluty, bez której sumy nie miałyby sensu. */
export function dodajKolumne(s: StanEdytora, zrodlo: ZrodloRaportu, klucz: string): StanEdytora {
  const kolumna = (pole: string) => ({
    id: nowyId(),
    pole,
    funkcja: '',
    przedzial: '',
    pl: '',
    en: '',
    inne: {},
  });
  const waluta = zrodlo.pola.find((p) => p.klucz === klucz)?.poleWaluty;
  const brakujeWaluty = waluta && !s.kolumny.some((k) => k.pole === waluta && !k.funkcja);
  return {
    ...s,
    kolumny: [...s.kolumny, kolumna(klucz), ...(brakujeWaluty ? [kolumna(waluta)] : [])],
  };
}

export function przesun<T>(lista: T[], indeks: number, o: number): T[] {
  const cel = indeks + o;
  if (cel < 0 || cel >= lista.length) {
    return lista;
  }
  const wynik = [...lista];
  const [element] = wynik.splice(indeks, 1);
  wynik.splice(cel, 0, element as T);
  return wynik;
}

/** Liczba pól wartości dopasowana do operatora. */
export function wartosciDla(operator: OperatorFiltra | undefined, wartosci: string[]): string[] {
  const maks = operator?.maksWartosci ?? 1;
  return maks > 2
    ? wartosci.filter((w) => w !== '')
    : Array.from({ length: maks }, (_, i) => wartosci[i] ?? '');
}

/** Plik z definicją raportu; `null`, gdy to nie jest raport. Treść i tak sprawdza serwer przy podglądzie i zapisie. */
export function zPliku(tekst: string): DaneRaportu | null {
  const obiekt = (v: unknown): v is Record<string, unknown> =>
    typeof v === 'object' && v !== null && !Array.isArray(v);
  const slownik = (v: unknown): Teksty =>
    obiekt(v)
      ? Object.fromEntries(
          Object.entries(v).filter((e): e is [string, string] => typeof e[1] === 'string'),
        )
      : {};
  const napis = (v: unknown) => (typeof v === 'string' ? v : '');
  const lista = (v: unknown) => (Array.isArray(v) ? (v as unknown[]).filter(obiekt) : []);
  try {
    const dane: unknown = JSON.parse(tekst);
    if (!obiekt(dane) || !obiekt(dane['definicja'])) {
      return null;
    }
    const d = dane['definicja'];
    if (typeof d['zrodlo'] !== 'string' || !Array.isArray(d['kolumny'])) {
      return null;
    }
    return {
      nazwa: slownik(dane['nazwa']),
      opis: slownik(dane['opis']),
      definicja: {
        zrodlo: d['zrodlo'],
        kolumny: lista(d['kolumny']).map((k) => ({
          pole: napis(k['pole']),
          funkcja: napis(k['funkcja']),
          przedzial: napis(k['przedzial']),
          etykieta: slownik(k['etykieta']),
        })),
        filtry: lista(d['filtry']).map((f) => ({
          pole: napis(f['pole']),
          operator: napis(f['operator']),
          wartosci: Array.isArray(f['wartosci'])
            ? (f['wartosci'] as unknown[]).filter((w) => typeof w === 'string')
            : [],
          pytaj: f['pytaj'] === true,
          etykieta: slownik(f['etykieta']),
        })),
        sortowanie: lista(d['sortowanie']).map((x) => ({
          kolumna: typeof x['kolumna'] === 'number' ? x['kolumna'] : -1,
          malejaco: x['malejaco'] === true,
        })),
        okres: napis(d['okres']),
        podsumowanie: d['podsumowanie'] !== false,
        wykres: d['wykres'] === true,
      },
    };
  } catch {
    return null;
  }
}
