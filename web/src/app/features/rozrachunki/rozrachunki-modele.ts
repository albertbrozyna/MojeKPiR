import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export const URL_ROZRACHUNKI = '/api/v1/rozrachunki';
export const URL_PLATNOSCI = '/api/v1/platnosci';
export const URL_PISMA = '/api/v1/windykacja/pisma';
export const URL_ROZNICE = '/api/v1/roznice-kursowe';

export interface MetadaneFormularzaRozrachunkow {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface Rozrachunek {
  id: string;
  rodzaj: string;
  zrodlo: string;
  dokumentId: string | null;
  numer: string;
  kontrahent: { id: string | null; nazwa: string | null; nip: string | null };
  dataDokumentu: string;
  termin: string | null;
  waluta: string;
  kwota: string;
  rozliczono: string;
  saldo: string;
  status: string;
  przeterminowany: boolean;
  dniPoTerminie: number;
  dataRozliczenia: string | null;
  uwagi: string | null;
  zmiany: { dokumentId: string; numer: string; data: string; kwota: string }[];
  zaplaty: {
    platnoscId: string;
    data: string;
    kierunek: string;
    forma: string;
    zrodlo: string;
    kwota: string;
    opis: string | null;
  }[];
}

export interface Platnosc {
  id: string;
  kierunek: string;
  zrodlo: string;
  data: string;
  kwota: string;
  waluta: string;
  forma: string;
  kontrahentId: string | null;
  kontrahentNazwa: string | null;
  opis: string | null;
  nierozliczono: string;
  kompensataId: string | null;
  anulowana: boolean;
  powodAnulowania: string | null;
  alokacje: { rozrachunekId: string; numer: string | null; kwota: string }[];
  ostrzezenia?: string[];
}

export interface RoznicaKursowa {
  id: string;
  platnoscId: string;
  numer: string;
  rodzaj: string;
  waluta: string;
  kwotaWaluty: string;
  kursDokumentu: string;
  kursZaplaty: string;
  tabelaNbp: string | null;
  kursDoWyjasnienia: boolean;
  kwota: string;
  cofnieta: boolean;
}

export interface PozycjaPisma {
  rozrachunekId: string;
  numer: string;
  termin: string;
  saldo: string;
  odsetki: string;
  okresy: {
    od: string;
    do: string;
    dni: number;
    zaleglosc: string;
    procent: string;
    odsetki: string;
  }[];
  rekompensata: { euro: string; kurs: string; tabelaNbp: string; kwota: string } | null;
}

/** Wyliczenie noty albo wezwania; wystawione pismo ma dodatkowo numer i dłużnika. */
export interface WyliczeniePisma {
  dataWystawienia: string;
  terminZaplaty: string;
  waluta: string;
  tresc: string;
  zaleglosc: string;
  odsetki: string;
  rekompensata: string;
  razem: string;
  pozycje: PozycjaPisma[];
}

export interface Pismo extends WyliczeniePisma {
  id: string;
  rodzaj: string;
  numer: string;
  dluznik: { id: string | null; nazwa: string | null; nip: string | null };
  anulowane: boolean;
  powodAnulowania: string | null;
}

export interface Saldo {
  waluta: string;
  naleznosci: string;
  naleznosciPrzeterminowane: string;
  zobowiazania: string;
  zobowiazaniaPrzeterminowane: string;
  bilans: string;
}

export function etykietaStatusuRozrachunku(status: string): string {
  switch (status) {
    case 'Otwarty':
      return $localize`do zapłaty`;
    case 'CzesciowoRozliczony':
      return $localize`zapłacony częściowo`;
    case 'Rozliczony':
      return $localize`zapłacony`;
    case 'Nadplata':
      return $localize`nadpłata do zwrotu`;
    case 'Anulowany':
      return $localize`anulowany`;
    default:
      return status;
  }
}

export function etykietaRoznicy(rodzaj: string): string {
  return rodzaj === 'Ujemna' ? $localize`Ujemna (koszt)` : $localize`Dodatnia (przychód)`;
}

export function etykietaKierunku(kierunek: string): string {
  return kierunek === 'Wyplyw' ? $localize`Wypływ` : $localize`Wpływ`;
}

/** Kwota bez znaku — działanie na tekście, bez liczb zmiennoprzecinkowych. */
export function bezZnaku(kwota: string): string {
  return kwota.startsWith('-') ? kwota.slice(1) : kwota;
}

/** Kierunek płatności, który zbliża saldo do zera: spłata przy saldzie dodatnim, zwrot przy nadpłacie. */
export function kierunekRozliczenia(r: Pick<Rozrachunek, 'rodzaj' | 'saldo'>): string {
  const zwrot = r.saldo.startsWith('-');
  return (r.rodzaj === 'Naleznosc') !== zwrot ? 'Wplyw' : 'Wyplyw';
}

/** Dzisiejsza data użytkownika w formacie pola daty. */
export function dzis(d = new Date()): string {
  const dwie = (n: number) => `${n}`.padStart(2, '0');
  return `${d.getFullYear()}-${dwie(d.getMonth() + 1)}-${dwie(d.getDate())}`;
}
