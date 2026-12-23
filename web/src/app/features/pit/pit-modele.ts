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
    default:
      return forma;
  }
}

export function komunikatOstrzezeniaPit(kod: string): string {
  switch (kod) {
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
