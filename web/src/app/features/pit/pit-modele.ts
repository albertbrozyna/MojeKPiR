import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export interface MetadaneFormularzaPit {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface ZaliczkaPit {
  okres: string;
  status: string;
  wersja: number;
  formaOpodatkowania: string;
  zaliczka: string;
  ostrzezenia: string[];
  wersje: {
    wersja: number;
    zatwierdzonoO: string;
    zaliczka: string;
    uzasadnienie: string | null;
  }[];
  [pole: string]: unknown;
}

export interface RozliczenieRocznePit {
  rok: number;
  formaOpodatkowania: string;
  przychod: string;
  koszty: string;
  dochod: string;
  straty: string;
  skladkiSpoleczne: string;
  skladkaZdrowotna: string;
  odliczeniaOdDochodu: string;
  podstawa: string;
  podatekObliczony: string;
  odliczeniaOdPodatku: string;
  podatek: string;
  wplacono: string;
  doZaplaty: string;
  nadplata: string;
  termin: string;
  ostrzezenia: string[];
}

export interface WynikFormyPit {
  forma: string;
  skladkaZdrowotna: string;
  odliczonaZdrowotna: string;
  podstawa: string;
  podatek: string;
  obciazenie: string;
  doDyspozycji: string;
  ostrzezenia: string[];
}

export interface SymulacjaPit {
  rok: number;
  przychod: string;
  koszty: string;
  miesiaceKsiegi: number;
  prognoza: boolean;
  skladkiSpoleczne: string;
  fundusze: string;
  formy: WynikFormyPit[];
  zalozenia: string[];
  ostrzezenia: string[];
  zastrzezenie: string;
}

export interface ScenariuszPit {
  id: string;
  nazwa: string;
  zalozenia: Record<string, unknown>;
}

export function etykietaStatusuPit(status: string): string {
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

export function etykietaFormyPit(forma: string): string {
  switch (forma) {
    case 'Skala':
      return $localize`Skala podatkowa (PIT-36)`;
    case 'Liniowy':
      return $localize`Podatek liniowy (PIT-36L)`;
    case 'Ryczalt':
      return $localize`Ryczałt od przychodów (PIT-28)`;
    default:
      return forma;
  }
}

export function komunikatOstrzezeniaPit(kod: string): string {
  switch (kod) {
    case 'pit.ostrzezenie.zawieszenie':
      return $localize`Działalność była zawieszona przez cały okres — nie ma zaliczki do wpłaty. Dochód z tego czasu wejdzie do pierwszej zaliczki po wznowieniu.`;
    case 'pit.ostrzezenie.kpir_otwarty':
      return $localize`Okres nie jest zamknięty w księdze — zaliczka może się zmienić.`;
    case 'pit.ostrzezenie.brak_spisu':
      return $localize`Jest remanent początkowy, ale brak zatwierdzonego spisu na koniec roku — dochód nie uwzględnia różnicy remanentów.`;
    case 'pit.ostrzezenie.rok_w_toku':
      return $localize`Rok jeszcze trwa — to prognoza z danych do dziś.`;
    default:
      return kod;
  }
}

export function komunikatSymulacjiPit(kod: string): string {
  switch (kod) {
    case 'pit.symulacja.kwoty_poprzedniego_roku':
      return $localize`Część kwot na ten rok nie jest jeszcze ogłoszona — przyjęto kwoty z poprzedniego roku.`;
    case 'zus.ostrzezenie.fundusze_nieogloszone':
      return $localize`Stopy Funduszu Pracy na ten rok nie są jeszcze ogłoszone — przyjęto ostatnie znane.`;
    case 'pit.symulacja.limit_zdrowotnej':
      return $localize`Składka zdrowotna przekracza roczny limit odliczenia przy podatku liniowym.`;
    case 'pit.symulacja.limit_ryczaltu':
      return $localize`Przychód przekracza limit ryczałtu — w następnym roku ta forma nie będzie dostępna.`;
    case 'pit.symulacja.warunki_ryczaltu':
      return $localize`Ryczałt nie jest dostępny dla każdej działalności. Sprawdź wyłączenia i stawkę dla swoich usług.`;
    case 'pit.symulacja.bez_odliczen_od_podatku':
      return $localize`Odliczenia od podatku działają tylko przy skali.`;
    case 'pit.symulacja.wybierz_stawke':
      return $localize`Wybierz stawkę ryczałtu, aby porównać też tę formę.`;
    case 'pit.symulacja.zalozenie.skladki_zaplacone':
      return $localize`Wszystkie składki należne za rok są zapłacone w tym roku.`;
    case 'pit.symulacja.zalozenie.koszty_bez_zus':
      return $localize`Koszty nie obejmują składek ZUS ani Funduszu Pracy. Program dolicza je osobno.`;
    case 'pit.symulacja.zalozenie.bez_remanentu':
      return $localize`Bez różnicy remanentów.`;
    case 'pit.symulacja.zalozenie.bez_malzonka':
      return $localize`Bez wspólnego rozliczenia z małżonkiem, innych dochodów i daniny solidarnościowej.`;
    default:
      return kod;
  }
}
