import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export interface MetadaneFormularzaZus {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface SkladkiZus {
  miesiac: string;
  status: string;
  wersja: number;
  wariant: string;
  dniUbezpieczenia: number;
  razem: string;
  ostrzezenia: string[];
  wersje: { wersja: number; zatwierdzonoO: string; razem: string; uzasadnienie: string | null }[];
  [pole: string]: unknown;
}

export interface RozliczenieRoczneZdrowotnej {
  rok: number;
  miesiace: number;
  podstawaObliczen: string;
  podstawaRoczna: string;
  skladkaRoczna: string;
  sumaNaleznych: string;
  sumaZaplaconych: string;
  doplata: string;
  zwrot: string;
  termin: string;
  ostrzezenia: string[];
}

export function etykietaStatusuZus(status: string): string {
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

export function etykietaWariantuZus(wariant: string): string {
  switch (wariant) {
    case 'Pelny':
      return $localize`Pełny ZUS`;
    case 'PreferencyjnyZus':
      return $localize`Preferencyjny ZUS`;
    case 'MalyZusPlus':
      return $localize`Mały ZUS Plus`;
    case 'UlgaNaStart':
      return $localize`Ulga na start`;
    case 'WakacjeSkladkowe':
      return $localize`Wakacje składkowe`;
    case 'Zawieszenie':
      return $localize`Zawieszenie działalności`;
    default:
      return wariant;
  }
}

export function komunikatOstrzezeniaZus(kod: string): string {
  switch (kod) {
    case 'zus.ostrzezenie.brak_ustawien':
      return $localize`Nie zapisano ustawień ZUS — przyjęto wartości domyślne, bez dobrowolnego chorobowego.`;
    case 'zus.ostrzezenie.kpir_otwarty':
      return $localize`Miesiąc, z którego liczy się dochód, nie jest zamknięty w księdze — składka zdrowotna może się zmienić.`;
    case 'zus.ostrzezenie.fundusze_nieogloszone':
      return $localize`Stopy funduszy na ten rok nie są jeszcze ogłoszone — to prognoza wg poprzedniego roku.`;
    case 'zus.ostrzezenie.mzp_brak_danych':
      return $localize`Mały ZUS Plus: brak danych za cały poprzedni rok. Podaj je w ustawieniach ZUS — na razie przyjęto podstawę pełną.`;
    case 'zus.ostrzezenie.mzp_dni':
      return $localize`Mały ZUS Plus: działalność w poprzednim roku trwała zbyt krótko — przyjęto podstawę pełną.`;
    case 'zus.ostrzezenie.mzp_limit':
      return $localize`Mały ZUS Plus: przychód poprzedniego roku przekroczył limit — przyjęto podstawę pełną.`;
    case 'zus.ostrzezenie.ewidencja_otwarta':
      return $localize`Próg składki zdrowotnej zależy od przychodów z otwartych miesięcy ewidencji — po ich zmianie może być inny.`;
    case 'zus.ostrzezenie.przychod_ryczaltu':
      return $localize`Próg składki zdrowotnej ustalono z przychodów w księdze i stanie początkowym — sprawdź go.`;
    case 'zus.ostrzezenie.rok_w_toku':
      return $localize`Rok składkowy jeszcze trwa — to prognoza z danych do dziś.`;
    case 'zus.ostrzezenie.ulga_za_dlugo':
      return $localize`Ulga trwa dłużej, niż pozwalają przepisy — sprawdź jej okres w danych firmy.`;
    default:
      return kod;
  }
}
