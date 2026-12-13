import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type StatusZadaniaOcr =
  | 'Oczekuje'
  | 'Przetwarzanie'
  | 'Gotowe'
  | 'Blad'
  | 'Zaakceptowane'
  | 'Odrzucone'
  | 'Wygaslo';

export interface RegionOcr {
  strona: number;
  x: number;
  y: number;
  szerokosc: number;
  wysokosc: number;
}

/** Pole szkicu: wartość znormalizowana, pewność 0–1, wskazówka źródłowa; `ekstraktor` = „reczne” oznacza wpis człowieka. */
export interface PoleSzkicu {
  wartosc: string | null;
  pewnosc: number;
  zrodlo: RegionOcr | null;
  fragment: string | null;
  ekstraktor: string | null;
}

export interface SzkicDokumentu {
  wersja: number;
  pola: Record<string, PoleSzkicu>;
  ostrzezenia: string[];
}

export interface ZadanieOcr {
  id: string;
  zalacznikId: string;
  numerWersji: number;
  status: StatusZadaniaOcr;
  silnik: string | null;
  ekstraktory: string | null;
  kodBledu: string | null;
  kontrahentId: string | null;
  utworzonoO: string;
  zakonczonoO: string | null;
  rozstrzygnietoO: string | null;
  wygasaO: string;
  szkic?: SzkicDokumentu | null;
}

export interface KontrahentOcrWybor {
  rola: 'sprzedawca' | 'nabywca';
  tryb: 'powiaz' | 'aktualizuj';
}

export interface AkceptacjaOcr {
  zadanie: ZadanieOcr;
  kontrahentId: string | null;
  kontrahentAkcja: 'utworzony' | 'powiazany' | 'zaktualizowany' | null;
}

/** Typy plików, dla których serwer potrafi odczytać dane (PDF z warstwą tekstową, skany PNG/JPEG przy skonfigurowanym Tesseract). */
export const TYPY_ODCZYTU_DANYCH: readonly string[] = ['application/pdf', 'image/png', 'image/jpeg'];

/** Pole szkicu w kolejności prezentacji; etykiety wyłącznie po stronie klienta (serwer zwraca klucze). */
export const POLA_SZKICU: readonly { klucz: string; etykieta: string; typ: 'text' | 'date' }[] = [
  { klucz: 'numerFaktury', etykieta: $localize`Numer faktury`, typ: 'text' },
  { klucz: 'dataWystawienia', etykieta: $localize`Data wystawienia`, typ: 'date' },
  { klucz: 'sprzedawcaNazwa', etykieta: $localize`Sprzedawca — nazwa`, typ: 'text' },
  { klucz: 'sprzedawcaNip', etykieta: $localize`Sprzedawca — NIP`, typ: 'text' },
  { klucz: 'nabywcaNazwa', etykieta: $localize`Nabywca — nazwa`, typ: 'text' },
  { klucz: 'nabywcaNip', etykieta: $localize`Nabywca — NIP`, typ: 'text' },
  { klucz: 'waluta', etykieta: $localize`Waluta`, typ: 'text' },
  { klucz: 'netto', etykieta: $localize`Netto`, typ: 'text' },
  { klucz: 'vat', etykieta: $localize`VAT`, typ: 'text' },
  { klucz: 'brutto', etykieta: $localize`Brutto`, typ: 'text' },
  { klucz: 'iban', etykieta: $localize`Rachunek (IBAN)`, typ: 'text' },
];

export type PoziomPewnosci = 'wysoka' | 'srednia' | 'niska' | 'reczna' | 'brak';

/** Podświetlanie: ≥ 0,85 wysoka, ≥ 0,6 średnia, niżej niska (do sprawdzenia przez człowieka). */
export function poziomPewnosci(pole: PoleSzkicu | undefined): PoziomPewnosci {
  if (!pole || pole.wartosc === null || pole.wartosc === '') {
    return 'brak';
  }
  if (pole.ekstraktor === 'reczne') {
    return 'reczna';
  }
  return pole.pewnosc >= 0.85 ? 'wysoka' : pole.pewnosc >= 0.6 ? 'srednia' : 'niska';
}

/** Czytelny opis kodu ostrzeżenia lub błędu zadania (`ocr.*`). */
export function opisKoduOcr(kod: string): string {
  const [baza, pole] = kod.split(':', 2);
  switch (baza) {
    case 'ocr.brak_warstwy_tekstowej':
      return $localize`PDF nie ma warstwy tekstowej (to skan) — wgraj skan jako obraz PNG/JPEG i skonfiguruj Tesseract (docs/OCR.md).`;
    case 'ocr.pdf_nieczytelny':
      return $localize`Nie udało się odczytać pliku PDF.`;
    case 'ocr.za_duzo_stron':
      return $localize`Dokument ma zbyt wiele stron.`;
    case 'ocr.timeout':
      return $localize`Odczyt przekroczył limit czasu.`;
    case 'ocr.brak_silnika':
      return $localize`Brak skonfigurowanego silnika odczytu dla tego typu pliku.`;
    case 'ocr.pusty_tekst':
      return $localize`Na dokumencie nie rozpoznano tekstu.`;
    case 'ocr.suma_niezgodna':
      return $localize`Netto + VAT nie zgadza się z brutto — sprawdź kwoty.`;
    case 'ocr.nip_sprzedawcy_rowny_nabywcy':
      return $localize`NIP sprzedawcy i nabywcy jest taki sam.`;
    case 'ocr.brak_pola':
      return $localize`Nie znaleziono pola: ${pole ?? ''}.`;
    case 'ocr.tekst_obciety':
      return $localize`Dokument jest długi — odczytano tylko jego początek.`;
    default:
      return kod;
  }
}

const API = '/api/v1/ocr';

/** Odczyt danych z dokumentów (ADR-060): szkic jest propozycją — dopiero akceptacja człowieka zapisuje wynik i ewentualnie kontrahenta. */
@Injectable({ providedIn: 'root' })
export class OcrService {
  private readonly http = inject(HttpClient);

  zlec = (zalacznikId: string, wersja?: number) =>
    firstValueFrom(this.http.post<ZadanieOcr>(`${API}/zadania`, { zalacznikId, wersja }));

  pobierz = (id: string) => firstValueFrom(this.http.get<ZadanieOcr>(`${API}/zadania/${id}`));

  akceptuj = (
    id: string,
    pola: Record<string, string | null>,
    kontrahent: KontrahentOcrWybor | null,
  ) =>
    firstValueFrom(
      this.http.post<AkceptacjaOcr>(`${API}/zadania/${id}/akceptuj`, { pola, kontrahent }),
    );

  odrzuc = (id: string) => firstValueFrom(this.http.post<ZadanieOcr>(`${API}/zadania/${id}/odrzuc`, {}));
}
