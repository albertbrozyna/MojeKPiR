import type { MetadaneListy, MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export interface ProblemKsef {
  kod: string;
  komunikat: string;
  blokuje: boolean;
}

/** Niezgodność pliku z wymogami KSeF albo schematem. */
export interface BladPlikuKsef {
  kod: string;
  komunikat: string;
  linia: number | null;
  pozycja: number | null;
  element: string | null;
}

export interface ObowiazekKsef {
  progSprzedazyRoku: string | null;
  rokProgu: number | null;
  progSprzedazyMiesiaca: string | null;
}

export interface SprawdzenieKsef {
  struktura: string;
  gotowa: boolean;
  problemy: ProblemKsef[];
  bledyPliku: BladPlikuKsef[];
  obowiazek: ObowiazekKsef | null;
}

/** Dane dokumentu zakupu odczytane z pliku — do uzupełnienia i zapisania przez użytkownika. */
export interface ZakupZKsef {
  struktura: string | null;
  typ: string;
  dane: Record<string, unknown> & { pozycje?: Record<string, unknown>[] | null };
  bruttoFaktury: string | null;
  uwagi: { kod: string; komunikat: string }[];
  bledyPliku: BladPlikuKsef[];
}

export interface PolaczenieKsef {
  wlaczona: boolean;
  pobieranieWlaczone: boolean;
  atrapa: boolean;
  dozwoloneSrodowiska: string[];
  skonfigurowane: boolean;
  srodowisko: string | null;
  metoda: string | null;
  nip: string | null;
  status: string | null;
  opisBledu: string | null;
  podmiot: string | null;
  wazneDo: string | null;
}

export interface MetadaneKsef {
  polaczenie: MetadanePola[];
  ukladPolaczenia: UkladZastosowany | null;
}

export interface WynikZbiorczyKsef {
  zlecone: number;
  pominiete: { fakturaId: string; numer: string; kod: string; powod: string }[];
  wiecej: boolean;
}

export interface WysylkaKsef {
  id: string;
  fakturaId: string;
  numerFaktury: string;
  dataWystawienia: string;
  srodowisko: string;
  status: string;
  numerKsef: string | null;
  dataNadania: string | null;
  offline: boolean;
  proby: number;
  nastepnaProbaO: string | null;
  kodBledu: number | null;
  blad: string | null;
  adresWeryfikacji: string | null;
}

/** Stan pobierania faktur zakupu; `kompletneDo` — do tej chwili program ma wszystkie faktury z KSeF. */
export interface ImportKsef {
  wlaczone: boolean;
  atrapa: boolean;
  gotowe: boolean;
  srodowisko: string | null;
  automatyczny: boolean;
  odDnia: string | null;
  interwalMinut: number;
  domyslnaKategoria: string | null;
  wToku: boolean;
  nastepnyO: string | null;
  wstrzymanyDo: string | null;
  kompletneDo: string | null;
  kodBledu: number | null;
  blad: string | null;
  doRozpatrzenia: number;
}

export interface MetadaneZakupowKsef {
  ustawienia: MetadanePola[];
  ukladUstawien: UkladZastosowany | null;
  import: MetadanePola[];
  ukladImportu: UkladZastosowany | null;
  pominiecie: MetadanePola[];
  ukladPominiecia: UkladZastosowany | null;
  domyslnaKategoria: string | null;
}

export interface FakturaZakupuKsef {
  id: string;
  srodowisko: string;
  status: string;
  numerKsef: string;
  numerFaktury: string;
  dataWystawienia: string;
  dataNadania: string;
  sprzedawcaNip: string;
  sprzedawcaNazwa: string | null;
  netto: string;
  vat: string;
  brutto: string;
  waluta: string;
  statusPliku: string;
  problem: string | null;
  dokumentId: string | null;
  powiazana: boolean;
  powod: string | null;
  wprowadzonyDokumentId: string | null;
}

export interface WynikImportuKsef {
  dokumentId: string;
  powiazana: boolean;
  nowyKontrahent: boolean;
  uwagi: { kod: string; komunikat: string }[];
}

/** Stan trybów offline; `zdarzenie` — trwająca awaria albo niedostępność KSeF. */
export interface StanOfflineKsef {
  wlaczona: boolean;
  atrapa: boolean;
  srodowisko: string | null;
  certyfikat: {
    numerSeryjny: string;
    podmiot: string | null;
    odcisk: string;
    wazneOd: string | null;
    wazneDo: string | null;
    wazny: boolean;
  } | null;
  zdarzenie: string | null;
}

export interface KomunikatKsef {
  id: string;
  rodzaj: string;
  od: string;
  do: string | null;
  podstawa: string;
  trwa: boolean;
  uniewazniony: boolean;
}

export interface MetadaneOfflineKsef {
  faktury: MetadaneListy;
  komunikaty: MetadaneListy;
  certyfikat: MetadanePola[];
  ukladCertyfikatu: UkladZastosowany | null;
  komunikat: MetadanePola[];
  ukladKomunikatu: UkladZastosowany | null;
  koniecKomunikatu: MetadanePola[];
  ukladKonca: UkladZastosowany | null;
}

/** Tryb dozwolony dla daty wystawienia; pusty `termin` — liczy się dopiero od końca zdarzenia. */
export interface TrybOfflineKsef {
  tryb: string;
  podstawa: string;
  termin: string | null;
  komunikat: string | null;
}

export interface PropozycjaOfflineKsef {
  srodowisko: string | null;
  przeszkoda: string | null;
  kodPrzeszkody: string | null;
  zalecany: string | null;
  tryby: TrybOfflineKsef[];
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
}

export interface FakturaOfflineKsef {
  id: string;
  fakturaId: string;
  wysylkaId: string;
  numerFaktury: string;
  dataWystawienia: string;
  srodowisko: string;
  tryb: string;
  uzasadnienie: string;
  status: string;
  termin: string | null;
  poTerminie: boolean;
  wystawionoO: string;
  statusWysylki: string;
  przeslanoO: string | null;
  numerKsef: string | null;
  kodBledu: number | null;
  blad: string | null;
  korektaTechniczna: boolean;
  ponowneDoslanie: boolean;
  adresFaktury: string;
  adresCertyfikatu: string;
}

/** Jedna strona uzgodnienia; `kompletneDo` — na kiedy aktualna jest lista z KSeF. */
export interface StronaUzgodnienia {
  wProgramie: number;
  wKsef: number;
  bledy: number;
  ostrzezenia: number;
  informacje: number;
  wyjasnione: number;
  odDnia: string | null;
  kompletneDo: string | null;
  pelneDane: boolean;
  uwagi: string[];
}

/** Podsumowanie okresu; pusta strona — brak uprawnienia do faktur albo zakupów. */
export interface UzgodnienieKsef {
  od: string;
  do: string;
  srodowisko: string;
  polaczenie: boolean;
  stan: string;
  sprzedaz: StronaUzgodnienia | null;
  zakupy: StronaUzgodnienia | null;
  liczniki: {
    regula: string;
    tytul: string;
    strona: string;
    otwarte: number;
    wyjasnione: number;
  }[];
}

export interface MetadaneUzgodnieniaKsef {
  wyjasnienie: MetadanePola[];
  ukladWyjasnienia: UkladZastosowany | null;
  importSprzedazy: MetadanePola[];
  ukladImportuSprzedazy: UkladZastosowany | null;
}

export interface RoznicaKsef {
  id: string;
  regula: string;
  tytul: string;
  coZrobic: string;
  strona: string;
  waga: string;
  stan: string;
  zmieniona: boolean;
  data: string;
  numer: string;
  numerKsef: string | null;
  kontrahent: string | null;
  kontrahentNip: string | null;
  kwota: string | null;
  waluta: string | null;
  odcisk: string;
  wartosci: {
    pole: string;
    etykieta: string;
    typ: string;
    program: string | null;
    ksef: string | null;
  }[];
  odnosniki: { kod: string; etykieta: string; link: string }[];
  zakupKsefId: string | null;
  dokumentId: string | null;
  historia: {
    id: string;
    uzasadnienie: string;
    kiedyO: string;
    cofnietoO: string | null;
    aktualne: boolean;
  }[];
}
