import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

/** Akcje faktury obsługiwane przez sam ekran (zapis, wystawienie, usunięcie szkicu) — pozostałe `_actions` renderuje pasek akcji. */
export const AKCJE_EKRANU_FAKTURY: ReadonlySet<string> = new Set(['edytuj', 'wystaw', 'usun']);

export interface SumaStawki {
  stawkaVat: string;
  netto: string;
  vat: string;
  brutto: string;
}

export interface StronaFaktury {
  nazwa: string;
  nip: string | null;
  kodKraju: string;
  adresL1: string;
  adresL2: string | null;
}

/** Odczyt faktury z API (kwoty jako decimal string). */
export interface Faktura {
  id: string;
  typDokumentu: string;
  status: string;
  numer: string | null;
  dataWystawienia: string;
  dataSprzedazy: string | null;
  sprzedawca: StronaFaktury | null;
  nabywca: StronaFaktury | null;
  kontrahentId: string | null;
  metodaLiczenia: string;
  metodaSumowaniaVat: string;
  pozycje: Record<string, unknown>[];
  podsumowanie: SumaStawki[];
  nettoRazem: string;
  vatRazem: string;
  bruttoRazem: string;
  ostrzezenia: string[];
  [pole: string]: unknown;
}

export interface MetadaneFormularzaFaktury {
  pola: MetadanePola[];
  polaPozycji: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface PozycjaWEdycji {
  klucz: number;
  wartosci: Record<string, unknown>;
}

export function etykietaStatusuFaktury(status: string): string {
  return status === 'Wystawiona' ? $localize`Wystawiona` : $localize`Szkic`;
}

/** Wartości początkowe nowej faktury: data wystawienia i sprzedaży = dziś, ceny netto (metoda kwoty podatku — domyślna z reguł serwera). */
export function wartosciNowejFaktury(dzis: string): Record<string, unknown> {
  return {
    dataWystawienia: dzis,
    dataSprzedazy: dzis,
    metodaLiczenia: 'OdNetto',
    mechanizmPodzielonejPlatnosci: false,
  };
}

export function wartosciNowejPozycji(): Record<string, unknown> {
  return { ilosc: '1' };
}

/** Wartości nagłówka z odczytanej faktury (formularz bierze pola po nazwach z metadanych); przepis zwolnienia mapowany na pole wejściowe. */
export function wartosciFaktury(f: Faktura): Record<string, unknown> {
  return { ...f, pozycje: undefined, podstawaZwolnieniaPrzepis: f['podstawaZwolnienia'] ?? null };
}

/** Payload `FakturaDane`: nagłówek z formularza, pozycje z formularzy pozycji (sprzedawca zawsze z profilu firmy po stronie serwera). */
export function daneFaktury(
  naglowek: Record<string, unknown>,
  pozycje: Record<string, unknown>[],
): Record<string, unknown> {
  return { ...naglowek, pozycje };
}

/** Etykieta stawki w podsumowaniu: liczbowy klucz reguły to procent, inne klucze (np. „zw”) pokazywane wprost. */
export function etykietaStawki(stawka: string): string {
  return /^\d+(\.\d+)?$/.test(stawka) ? `${stawka}%` : stawka;
}

/** Ostrzeżenia serwera to kody komunikatów — tłumaczenie po stronie klienta dla znanych kodów, inne pokazywane jako kod. */
export function komunikatOstrzezenia(kod: string): string {
  switch (kod) {
    case 'faktura.ostrzezenie.termin_wystawienia':
      return $localize`Data wystawienia po terminie z art. 106i ust. 1 — sprawdź, czy nie zachodzi wyjątek.`;
    case 'faktura.ostrzezenie.za_wczesnie':
      return $localize`Faktura wystawiona wcześniej niż 60 dni przed sprzedażą (art. 106i ust. 7).`;
    case 'faktura.ostrzezenie.mpp_do_sprawdzenia':
      return $localize`Kwota przekracza próg MPP — sprawdź, czy sprzedaż obejmuje pozycje z załącznika nr 15.`;
    default:
      return kod;
  }
}
