import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export interface MetadaneFormularzaVat {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

/** Oznaczenia wiersza JPK_V7; `kody` — kod GTU lub procedury → czy zaznaczony. */
export interface OznaczeniaJpk {
  dowod: string | null;
  typDokumentu: string | null;
  kody: Record<string, boolean>;
}

export interface ZapisVat {
  id: string;
  rejestr: string;
  rodzaj: string;
  status: string;
  dokumentId: string;
  dokumentTyp: string;
  numer: string;
  dataWystawienia: string;
  dataVat: string;
  miesiac: string | null;
  powodOczekiwania: string | null;
  uzasadnienie: string | null;
  kontrahent: { nazwa: string; nip: string | null } | null;
  stawki: {
    stawka: string;
    netto: string;
    vat: string;
    odliczenie: string;
    srodkiTrwale: boolean;
  }[];
  nettoRazem: string;
  vatRazem: string;
  kwotaPodatku: string;
  rozliczony: boolean;
  oznaczenia: OznaczeniaJpk;
}

export interface WersjaRozliczeniaVat {
  wersja: number;
  zatwierdzonoO: string;
  vatNalezny: string;
  vatNaliczony: string;
  doWplaty: string;
  doZwrotu: string;
  doPrzeniesienia: string;
  uzasadnienie: string | null;
}

export interface RozliczenieVat {
  okres: string;
  nazwa: string;
  status: string;
  wersja: number;
  stawki: { stawka: string; podstawa: string; podatek: string }[];
  zakupy: {
    nettoSrodkiTrwale: string;
    vatSrodkiTrwale: string;
    nettoPozostale: string;
    vatPozostale: string;
    korektaSrodkiTrwale?: string;
    korektaPozostale?: string;
  } | null;
  /** Suma wpłat zapisanych dla okresu. */
  zaplacono?: string;
  pozostaloDoZaplaty?: string;
  liczbaZapisow: number;
  liczbaOczekujacych: number;
  ostrzezenia: string[];
  wersje: WersjaRozliczeniaVat[];
  [pole: string]: unknown;
}

export interface LimitZwolnieniaVat {
  rok: number;
  limit: string;
  proporcjonalny: boolean;
  sprzedaz: string;
  wykorzystanieProc: string;
  poziom: string;
  dataPrzekroczenia: string | null;
  numerPrzekroczenia: string | null;
  sprzedazPoprzedniegoRoku: string;
  czynnyPodatnik: boolean | null;
}

export interface PozycjaVatUe {
  sekcja: string;
  kraj: string;
  numer: string;
  kwota: string;
}

export interface InformacjaVatUe {
  miesiac: string;
  termin: string;
  status: string;
  wersja: number;
  razem: string;
  pozycje: PozycjaVatUe[];
  zmiany: { bylo: PozycjaVatUe | null; jest: PozycjaVatUe | null }[];
  bezNumeru: string[];
  niepotwierdzoneVies: string[];
  ostrzezenia: string[];
  wersje: {
    wersja: number;
    formularz: string;
    zatwierdzonoO: string;
    razem: string;
    uzasadnienie: string | null;
  }[];
  [pole: string]: unknown;
}

export function etykietaSekcjiVatUe(sekcja: string): string {
  switch (sekcja) {
    case 'Dostawy':
      return $localize`Dostawa towarów`;
    case 'Nabycia':
      return $localize`Nabycie towarów`;
    case 'Uslugi':
      return $localize`Świadczenie usług`;
    default:
      return sekcja;
  }
}

export function etykietaStatusuRozliczenia(status: string): string {
  switch (status) {
    case 'Robocze':
      return $localize`Robocze`;
    case 'Zatwierdzone':
      return $localize`Zatwierdzone`;
    case 'WymagaKorekty':
      return $localize`Wymaga korekty`;
    default:
      return status;
  }
}

export function komunikatOstrzezeniaVat(kod: string): string {
  switch (kod) {
    case 'vat.ostrzezenie.oczekujace':
      return $localize`Są zapisy czekające na zapłatę, potwierdzenie korekty albo dowody wywozu — nie wchodzą do tego rozliczenia.`;
    case 'vat.ostrzezenie.stawka_krajowa':
      return $localize`Są dostawy bez dowodów wywozu, za które w tym okresie należy się już podatek według stawki krajowej.`;
    case 'vat.ostrzezenie.luka':
      return $localize`Poprzedni okres nie jest zatwierdzony — kwota do przeniesienia może się zmienić.`;
    case 'vat.ostrzezenie.nadplata':
      return $localize`Zapisane wpłaty są wyższe niż podatek do zapłaty za ten okres. Sprawdź kwoty, a jeśli są poprawne, rozlicz nadpłatę z urzędem skarbowym.`;
    case 'vat.ostrzezenie.wplata_inny_okres':
      return $localize`Są wpłaty zapisane za miesiąc, choć VAT rozliczasz za kwartał (albo odwrotnie). Nie wliczają się do zapłaty — usuń je i wpisz z właściwym okresem.`;
    case 'vat.ostrzezenie.ue_brak_numeru':
      return $localize`Kontrahenci części dokumentów nie mają właściwego numeru VAT-UE — bez niego informacji nie można zatwierdzić.`;
    case 'vat.ostrzezenie.ue_dowody':
      return $localize`Są dostawy do innego państwa UE bez dowodów dostarczenia — nie wchodzą do informacji.`;
    case 'vat.ostrzezenie.ue_vies':
      return $localize`VIES nie potwierdził części numerów z tej informacji. Sprawdź je u kontrahentów przed wysłaniem.`;
    case 'vat.ostrzezenie.ue_niezarejestrowana':
      return $localize`W ustawieniach firma nie jest zarejestrowana do VAT-UE, a ten miesiąc zawiera transakcje z UE. Zgłoś rejestrację i dopisz ją w ustawieniach firmy.`;
    case 'vat.ostrzezenie.ue_zwolniony':
      return $localize`Są tu transakcje z czasu zwolnienia z VAT. Zwolniony wykazuje usługi dla podatników z UE i nabycia wewnątrzwspólnotowe, a przed pierwszą taką transakcją rejestruje się do VAT-UE.`;
    case 'vat.ostrzezenie.status_vat':
      return $localize`Część sprzedaży przypada na dni, w których firma nie jest czynnym podatnikiem VAT.`;
    default:
      return kod;
  }
}

export function komunikatOczekiwania(powod: string): string {
  switch (powod) {
    case 'zaplata':
      return $localize`Czeka na zapłatę — podaj jej datę.`;
    case 'dowody_wdt':
      return $localize`Czeka na dowody dostarczenia towaru do innego państwa UE — podaj dzień ich otrzymania.`;
    case 'dowody_wywozu':
      return $localize`Czeka na dowody wywozu towaru poza UE — podaj dzień ich otrzymania.`;
    case 'potwierdzenie_korekty':
      return $localize`Czeka na uzgodnienie i spełnienie warunków korekty — podaj datę.`;
    default:
      return powod;
  }
}

export function komunikatLimitu(l: LimitZwolnieniaVat): string {
  if (l.poziom === 'przekroczony') {
    return l.dataPrzekroczenia
      ? $localize`Limit zwolnienia z VAT przekroczony ${l.dataPrzekroczenia}:data: dokumentem ${l.numerPrzekroczenia ?? ''}:numer:.`
      : $localize`Sprzedaż poprzedniego roku przekroczyła limit zwolnienia z VAT.`;
  }
  return $localize`Wykorzystano ${l.wykorzystanieProc}:procent:% limitu zwolnienia z VAT.`;
}
