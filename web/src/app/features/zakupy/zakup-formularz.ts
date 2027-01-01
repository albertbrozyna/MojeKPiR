import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';
import type { KursFaktury, StronaFaktury } from '../faktury/faktura-formularz';

/** Akcje dokumentu zakupu obsługiwane przez sam ekran — pozostałe `_actions` renderuje pasek akcji. */
export const AKCJE_EKRANU_ZAKUPU: ReadonlySet<string> = new Set([
  'edytuj',
  'zatwierdz',
  'nie_duplikat',
  'usun',
  'anuluj',
  'koryguj',
]);

/** Typ dokumentu korygującego inny dokument zakupu. */
export const TYP_KOREKTY = 'FZK';

/** Podobny dokument w tej samej firmie; twardy blokuje zatwierdzenie, miękki wymaga potwierdzenia. */
export interface DuplikatZakupu {
  id: string;
  numerObcy: string;
  dataWystawienia: string;
  bruttoRazem: string;
  status: string;
  kryterium: string;
  twardy: boolean;
}

/** Korekta wskazanego dokumentu zakupu. */
export interface KorektaZakupuSkrot {
  id: string;
  numerObcy: string;
  dataWystawienia: string;
  status: string;
  bruttoRazem: string;
}

/** Odczyt dokumentu zakupu z API (kwoty jako decimal string). */
export interface DokumentZakupu {
  id: string;
  typDokumentu: string;
  status: string;
  numerObcy: string;
  dataWystawienia: string;
  dostawca: StronaFaktury | null;
  kontrahentId: string | null;
  waluta: string;
  kurs?: KursFaktury | null;
  pozycje: Record<string, unknown>[];
  nettoRazem: string;
  vatRazem: string;
  bruttoRazem: string;
  vatOdliczony: string | null;
  /** Zakup zagraniczny: podatek należny rozlicza nabywca. */
  rodzajZagraniczny?: string | null;
  vatNalezny?: string | null;
  dzienObowiazkuVat?: string | null;
  kursVat?: KursFaktury | null;
  kosztRazem: string | null;
  powodAnulowania: string | null;
  ostrzezenia: string[];
  duplikaty: DuplikatZakupu[];
  /** Dzień ujęcia w kosztach — dla korekty zależy od przyczyny. */
  dataKosztu?: string;
  korekta?: { korygowanyId: string | null; korygowanyNumer: string } | null;
  korekty?: KorektaZakupuSkrot[];
  [pole: string]: unknown;
}

export interface MetadaneFormularzaZakupu {
  pola: MetadanePola[];
  polaPozycji: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export function etykietaStatusuZakupu(status: string): string {
  switch (status) {
    case 'Zatwierdzony':
      return $localize`Zatwierdzony`;
    case 'Anulowany':
      return $localize`Anulowany`;
    default:
      return $localize`Szkic`;
  }
}

export function tytulZakupu(typ: string | null): string {
  switch (typ) {
    case 'RACH':
      return $localize`Rachunek`;
    case 'PAR':
      return $localize`Paragon z NIP`;
    case TYP_KOREKTY:
      return $localize`Korekta zakupu`;
    case 'DW':
      return $localize`Dowód wewnętrzny`;
    case 'NOTA':
      return $localize`Nota księgowa`;
    case 'WB':
      return $localize`Dowód opłaty bankowej lub pocztowej`;
    case null:
    case 'FZ':
      return $localize`Faktura zakupu`;
    default:
      return typ;
  }
}

/** Treść nowego dokumentu podana przez inny ekran w stanie nawigacji (np. rata leasingu); użytkownik sprawdza ją przed zapisem. */
export interface SzablonZakupu {
  naglowek: Record<string, unknown>;
  pozycje: Record<string, unknown>[];
}

export const STAN_SZABLONU = 'szablonZakupu';

export function szablonZakupu(stan: unknown): SzablonZakupu | null {
  const s = (stan as Record<string, unknown> | null)?.[STAN_SZABLONU] as SzablonZakupu | undefined;
  return s && Array.isArray(s.pozycje) ? s : null;
}

export function wartosciNowegoZakupu(
  dzis: string,
  korygowanyId: string | null = null,
): Record<string, unknown> {
  return {
    dataWystawienia: dzis,
    dataWplywu: dzis,
    waluta: 'PLN',
    ...(korygowanyId ? { korekta: { korygowanyId } } : {}),
  };
}

/** Wartości nagłówka: kurs trafia do pól formularza tylko wtedy, gdy podano go ręcznie. */
export function wartosciZakupu(d: DokumentZakupu): Record<string, unknown> {
  return {
    ...d,
    pozycje: undefined,
    kursReczny: d.kurs?.zrodlo === 'Reczny' ? d.kurs.kurs : null,
    kursUzasadnienie: d.kurs?.uzasadnienie ?? null,
  };
}

/** Typy dokumentów, które można wypełnić plikiem faktury z KSeF. */
export function typZPlikuKsef(typ: string | null): boolean {
  return typ === null || typ === 'FZ' || typ === TYP_KOREKTY;
}

/** Payload `DokumentZakupuDane`; dostawca bez kontrahenta (np. z importu) jest zachowywany, bo formularz go nie edytuje. */
export function daneZakupu(
  naglowek: Record<string, unknown>,
  pozycje: Record<string, unknown>[],
  dostawca: StronaFaktury | null,
): Record<string, unknown> {
  return { ...naglowek, dostawca: naglowek['kontrahentId'] ? null : dostawca, pozycje };
}

/** Ostrzeżenia serwera to kody — nieznany kod pokazywany wprost. */
export function komunikatOstrzezeniaZakupu(kod: string): string {
  switch (kod) {
    case 'zakup.ostrzezenie.brak_statusu_vat':
      return $localize`Ustaw status VAT firmy — bez niego nie zatwierdzisz dokumentu z podatkiem.`;
    case 'zakup.ostrzezenie.brak_prawa_do_odliczenia':
      return $localize`Firma nie jest czynnym podatnikiem VAT — podatek zwiększa koszt.`;
    case 'zakup.ostrzezenie.vat_9m':
      return $localize`Firma jest zwolniona z VAT, ale podatek od tego zakupu i tak trzeba rozliczyć osobną deklaracją (VAT-8 albo VAT-9M). Program jej nie przygotowuje.`;
    case 'zakup.ostrzezenie.vat_ue_dostawcy':
      return $localize`Dostawca nie ma numeru VAT-UE z innego kraju UE. Sprawdź, czy wybrano właściwy rodzaj zakupu — numer jest potrzebny w informacji podsumowującej.`;
    case 'zakup.ostrzezenie.vat_ue_niezarejestrowana':
      return $localize`W ustawieniach firma nie jest zarejestrowana do VAT-UE, a ten zakup tego wymaga (art. 97 ustawy o VAT). Zgłoś rejestrację i dopisz ją w ustawieniach.`;
    case 'zakup.ostrzezenie.paragon_powyzej_progu':
      return $localize`Kwota przekracza próg faktury uproszczonej — potrzebna jest zwykła faktura.`;
    case 'zakup.ostrzezenie.paragon_po_terminie':
      return $localize`Data wystawienia po ostatnim dniu, w którym paragon z NIP jest uznawany za fakturę — sprawdź, czy sprzedawca wystawił fakturę.`;
    case 'zakup.ostrzezenie.procent_inny_niz_kategoria':
      return $localize`Procent odliczenia VAT lub kosztu w pozycji różni się od domyślnego dla kategorii — sprawdź albo wyczyść pole, żeby wrócić do domyślnego.`;
    case 'zakup.ostrzezenie.vat_inny_niz_stawka':
      return $localize`Kwota VAT w pozycji nie zgadza się ze stawką — sprawdź albo wyczyść pole, żeby policzyć ją od nowa.`;
    case 'zakup.ostrzezenie.rachunek_spoza_wykazu':
      return $localize`Dostawca ma rachunek, którego nie było w wykazie podatników VAT. Sprawdź numer rachunku przed zapłatą.`;
    case 'zakup.ostrzezenie.dostawca_nieczynny_vat':
      return $localize`Według ostatniego sprawdzenia dostawca nie jest czynnym podatnikiem VAT, a dokument zawiera VAT. Wyjaśnij to przed odliczeniem podatku.`;
    case 'faktura.ostrzezenie.brak_kursu':
      return $localize`Nie udało się ustalić kursu waluty — zostanie pobrany przy zatwierdzeniu albo podaj go ręcznie.`;
    default:
      return kod;
  }
}
