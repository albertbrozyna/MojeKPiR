import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

/** Akcje faktury obsługiwane przez sam ekran (zapis, wystawienie, usunięcie szkicu) — pozostałe `_actions` renderuje pasek akcji. */
export const AKCJE_EKRANU_FAKTURY: ReadonlySet<string> = new Set([
  'edytuj',
  'wystaw',
  'usun',
  'koryguj',
  'kolejna_zaliczka',
  'rozlicz',
  'faktura_z_proformy',
  'zaliczka_z_proformy',
  'pdf',
  'duplikat',
  'wyslij_email',
  'ksef_sprawdz',
  'ksef_xml',
  'ksef_wyslij',
  'ksef_offline',
  'powtarzaj',
]);

/** Akcje, które pobierają plik z adresu akcji. */
export const AKCJE_POBIERAJACE_PLIK: ReadonlySet<string> = new Set(['pdf', 'duplikat', 'ksef_xml']);

/** Akcje, które tworzą nowy szkic z bieżącego dokumentu — po wykonaniu ekran przechodzi do niego. */
export const AKCJE_TWORZACE_SZKIC: ReadonlySet<string> = new Set([
  'koryguj',
  'kolejna_zaliczka',
  'rozlicz',
  'faktura_z_proformy',
  'zaliczka_z_proformy',
]);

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

/** Część korygująca (faktura typu FVK): stan przed korektą i po niej — sumy samej faktury są różnicą. */
export interface Korekta {
  korygowanaFakturaId: string;
  nrKorekty: number;
  korygowanyNumer: string;
  korygowanaDataWystawienia: string;
  przyczynaKod: string | null;
  charakter: string | null;
  przyczynaOpis: string | null;
  nabywcaPrzed: StronaFaktury | null;
  pozycjePrzed: Record<string, unknown>[];
  bruttoPrzed: string;
  bruttoPo: string;
}

export interface KursFaktury {
  kurs: string;
  dataTabeli: string | null;
  numerTabeli: string | null;
  zrodlo: string;
  uzasadnienie: string | null;
}

export interface KorektaSkrot {
  id: string;
  nrKorekty: number;
  status: string;
  numer: string | null;
  dataWystawienia: string;
  bruttoRazem: string;
}

/** Zamówienie na fakturze zaliczkowej i końcowej: wartość całości, wcześniejsze zaliczki i kwota pozostała. */
export interface Zamowienie {
  kwotaZaliczki: string | null;
  zaliczki: {
    numer: string;
    dataWystawienia: string;
    netto: string;
    vat: string;
    brutto: string;
  }[];
  wartoscBrutto: string;
  pozostaloBrutto: string;
}

export interface DokumentZamowienia {
  id: string;
  nrWZamowieniu: number;
  rodzaj: string;
  status: string;
  numer: string | null;
  dataWystawienia: string;
  bruttoRazem: string;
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
  adnotacje?: string[];
  korekta?: Korekta | null;
  rodzaj?: string;
  zamowienie?: Zamowienie | null;
  proformaId?: string | null;
  waluta?: string;
  kurs?: KursFaktury | null;
  podsumowaniePln?: SumaStawki[] | null;
  bruttoRazemPln?: string | null;
  [pole: string]: unknown;
}

export interface MetadaneFormularzaFaktury {
  pola: MetadanePola[];
  polaPozycji: MetadanePola[];
  uklad?: UkladZastosowany | null;
  /** Dostęp do katalogu w edytorze pozycji; brak = pozycje wypełnia się tylko ręcznie. */
  katalog?: { wybor: boolean; zapis: boolean } | null;
}

export interface PozycjaWEdycji {
  klucz: number;
  /** Wartości początkowe formularza — zmiana referencji odtwarza formularz i kasuje wpisane dane. */
  wartosci: Record<string, unknown>;
}

export interface PozycjaFakturyWEdycji extends PozycjaWEdycji {
  /** Powiązana pozycja katalogu (poza formularzem, bo to nie treść faktury). */
  katalogId: string | null;
}

export function etykietaStatusuFaktury(status: string): string {
  return status === 'Wystawiona' ? $localize`Wystawiona` : $localize`Szkic`;
}

/** Tytuł dokumentu wg rodzaju; korekta ma pierwszeństwo, bo zachowuje rodzaj faktury korygowanej. */
export function tytulDokumentu(f: { rodzaj?: string; korekta?: unknown }): string {
  if (f.korekta) {
    return $localize`Faktura korygująca`;
  }
  switch (f.rodzaj) {
    case 'Zaliczkowa':
      return $localize`Faktura zaliczkowa`;
    case 'Koncowa':
      return $localize`Faktura końcowa`;
    case 'Proforma':
      return $localize`Proforma`;
    default:
      return $localize`Faktura`;
  }
}

/** Wartości początkowe nowej faktury: data wystawienia i sprzedaży = dziś, ceny netto (metoda kwoty podatku — domyślna z reguł serwera). */
export function wartosciNowejFaktury(dzis: string): Record<string, unknown> {
  return {
    dataWystawienia: dzis,
    dataSprzedazy: dzis,
    metodaLiczenia: 'OdNetto',
    waluta: 'PLN',
    mechanizmPodzielonejPlatnosci: false,
  };
}

export function wartosciNowejPozycji(): Record<string, unknown> {
  return { ilosc: '1' };
}

/** Wartości nagłówka z odczytanej faktury (formularz bierze pola po nazwach z metadanych); przepis zwolnienia mapowany na pole wejściowe. */
export function wartosciFaktury(f: Faktura): Record<string, unknown> {
  return {
    ...f,
    pozycje: undefined,
    podstawaZwolnieniaPrzepis: f['podstawaZwolnienia'] ?? null,
    przyczynaKorektyKod: f.korekta?.przyczynaKod ?? null,
    przyczynaKorektyOpis: f.korekta?.przyczynaOpis ?? null,
    aktualizujNabywce: false,
    kwotaZaliczki: f.zamowienie?.kwotaZaliczki ?? null,
    kursReczny: f.kurs?.zrodlo === 'Reczny' ? f.kurs.kurs : null,
    kursUzasadnienie: f.kurs?.uzasadnienie ?? null,
  };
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
  switch (stawka) {
    case 'wdt':
      return $localize`0% WDT`;
    case 'eksport':
      return $localize`0% eksport`;
    case 'np-ue':
      return $localize`np. (UE)`;
    case 'np':
      return $localize`np.`;
    case 'wnt':
      return $localize`WNT`;
    case 'import-uslug-ue':
      return $localize`import usług (UE)`;
    case 'import-uslug':
      return $localize`import usług`;
    case 'dostawa-nabywca':
      return $localize`dostawa rozliczana przez nabywcę`;
  }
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
    case 'faktura.ostrzezenie.brak_kursu':
      return $localize`Nie udało się ustalić kursu waluty — zostanie pobrany przy wystawieniu albo podaj go ręcznie.`;
    case 'faktura.ostrzezenie.vat_ue':
      return $localize`Transakcja wymaga rejestracji do VAT-UE — sprawdź swoją rejestrację i numer nabywcy w systemie VIES.`;
    case 'faktura.ostrzezenie.vat_ue_niezarejestrowana':
      return $localize`W ustawieniach firma nie jest zarejestrowana do VAT-UE. Zgłoś rejestrację przed pierwszą taką transakcją (art. 97 ustawy o VAT) i dopisz ją w ustawieniach.`;
    case 'faktura.ostrzezenie.wdt_zwolniony':
      return $localize`Firma zwolniona z VAT ze względu na obrót nie dokonuje wewnątrzwspólnotowej dostawy towarów (art. 13 ust. 6 ustawy o VAT), chyba że sprzedaje nowy środek transportu. Sprawdź stawkę.`;
    case 'faktura.ostrzezenie.vies_niepotwierdzony':
      return $localize`VIES nie potwierdził numeru VAT UE nabywcy. Wyjaśnij to przed wystawieniem — bez ważnego numeru dostawa towarów nie ma stawki 0%.`;
    case 'faktura.ostrzezenie.dowody':
      return $localize`Stawka 0% wymaga dowodów wywozu towaru — do ich otrzymania faktura czeka w ewidencji VAT.`;
    case 'faktura.ostrzezenie.zaliczka_calosc':
      return $localize`Zaliczki obejmują całą wartość zamówienia — faktury końcowej się nie wystawia; przychód w dniu sprzedaży zaksięguj ręcznie.`;
    default:
      return kod;
  }
}
