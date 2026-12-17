import {
  DanePozycjiSpisu,
  DaneSpisu,
  MetodaWyceny,
  PRZYCZYNY_SPISU,
  Spis,
  czyPoprawnaLiczba,
  liczbaJakoTekst,
} from '../../core/kpir/spisy.service';

/** Pozycja spisu w edycji — liczby jako tekst wpisany przez użytkownika (przecinek lub kropka). */
export interface PozycjaEdycji {
  opis: string;
  jednostkaMiary: string;
  ilosc: string;
  cena: string;
  obcy: boolean;
  wlasciciel: string;
  pozaZakladem: boolean;
  metodaWyceny: string;
  cenaZakupu: string;
  kosztMaterialow: string;
}

export interface SpisEdycji {
  przyczyna: string;
  dataSpisu: string;
  wlasciciel: string;
  wskaznikKosztowUbocznychProc: string;
  pomniejszenieArt22p: string;
  pomniejszenieNieuregulowane: string;
  uwagi: string;
  pozycje: PozycjaEdycji[];
}

export function etykietaPrzyczyny(kod: string): string {
  switch (kod) {
    case 'poczatek_roku':
      return $localize`Na dzień 1 stycznia`;
    case 'koniec_roku':
      return $localize`Na koniec roku podatkowego`;
    case 'rozpoczecie_dzialalnosci':
      return $localize`Rozpoczęcie działalności w ciągu roku`;
    case 'utrata_prawa_do_ryczaltu':
      return $localize`Utrata prawa do ryczałtu`;
    case 'zmiana_wspolnika':
      return $localize`Zmiana wspólnika`;
    case 'zmiana_proporcji_udzialow':
      return $localize`Zmiana proporcji udziałów`;
    case 'likwidacja_dzialalnosci':
      return $localize`Likwidacja działalności`;
    case 'spis_miesieczny':
      return $localize`Spis miesięczny`;
    case 'zarzadzony_przez_naczelnika_us':
      return $localize`Spis zarządzony przez naczelnika urzędu skarbowego`;
    default:
      return kod;
  }
}

export function przyczynyDoWyboru(): { kod: string; etykieta: string }[] {
  return PRZYCZYNY_SPISU.map((kod) => ({ kod, etykieta: etykietaPrzyczyny(kod) }));
}

export function etykietaStatusuSpisu(status: string): string {
  return status === 'Zatwierdzony' ? $localize`Zatwierdzony` : $localize`Roboczy`;
}

export function pustaPozycja(): PozycjaEdycji {
  return {
    opis: '',
    jednostkaMiary: '',
    ilosc: '',
    cena: '',
    obcy: false,
    wlasciciel: '',
    pozaZakladem: false,
    metodaWyceny: '',
    cenaZakupu: '',
    kosztMaterialow: '',
  };
}

export function pustySpis(dzis: string): SpisEdycji {
  return {
    przyczyna: 'koniec_roku',
    dataSpisu: dzis,
    wlasciciel: '',
    wskaznikKosztowUbocznychProc: '',
    pomniejszenieArt22p: '0',
    pomniejszenieNieuregulowane: '0',
    uwagi: '',
    pozycje: [pustaPozycja()],
  };
}

export function zSpisu(s: Spis): SpisEdycji {
  return {
    przyczyna: s.przyczyna,
    dataSpisu: s.dataSpisu,
    wlasciciel: s.wlasciciel,
    wskaznikKosztowUbocznychProc: s.wskaznikKosztowUbocznychProc ?? '',
    pomniejszenieArt22p: s.pomniejszenieArt22p,
    pomniejszenieNieuregulowane: s.pomniejszenieNieuregulowane,
    uwagi: s.uwagi ?? '',
    pozycje: s.pozycje.map((p) => ({
      opis: p.opis,
      jednostkaMiary: p.jednostkaMiary,
      ilosc: p.ilosc,
      cena: p.cena ?? '',
      obcy: p.obcy,
      wlasciciel: p.wlasciciel ?? '',
      pozaZakladem: p.pozaZakladem,
      metodaWyceny: p.metodaWyceny ?? '',
      cenaZakupu: p.cenaZakupu ?? '',
      kosztMaterialow: p.kosztMaterialow ?? '',
    })),
  };
}

const tekst = (v: string): string | null => (v.trim() === '' ? null : v.trim());

export function doDanych(s: SpisEdycji): DaneSpisu {
  return {
    przyczyna: tekst(s.przyczyna),
    dataSpisu: s.dataSpisu,
    wlasciciel: tekst(s.wlasciciel),
    pozycje: s.pozycje.map((p): DanePozycjiSpisu => ({
      opis: tekst(p.opis),
      jednostkaMiary: tekst(p.jednostkaMiary),
      ilosc: liczbaJakoTekst(p.ilosc) ?? '0',
      cena: liczbaJakoTekst(p.cena),
      obcy: p.obcy,
      wlasciciel: p.obcy ? tekst(p.wlasciciel) : null,
      pozaZakladem: p.pozaZakladem,
      metodaWyceny: tekst(p.metodaWyceny),
      cenaZakupu: liczbaJakoTekst(p.cenaZakupu),
      kosztMaterialow: liczbaJakoTekst(p.kosztMaterialow),
    })),
    wskaznikKosztowUbocznychProc: liczbaJakoTekst(s.wskaznikKosztowUbocznychProc),
    pomniejszenieArt22p: liczbaJakoTekst(s.pomniejszenieArt22p) ?? '0',
    pomniejszenieNieuregulowane: liczbaJakoTekst(s.pomniejszenieNieuregulowane) ?? '0',
    uwagi: tekst(s.uwagi),
  };
}

/** Walidacja po stronie klienta (szybka informacja zwrotna); reguły merytoryczne egzekwuje serwer. Zwraca listę komunikatów. */
export function bledyKlienta(s: SpisEdycji): string[] {
  const bledy: string[] = [];
  if (!s.dataSpisu) {
    bledy.push($localize`Podaj datę spisu.`);
  }
  if (s.pozycje.length === 0) {
    bledy.push($localize`Dodaj co najmniej jedną pozycję spisu.`);
  }
  s.pozycje.forEach((p, i) => {
    const nr = i + 1;
    if (p.opis.trim() === '') {
      bledy.push($localize`Pozycja ${nr} — podaj opis.`);
    }
    const ilosc = liczbaJakoTekst(p.ilosc);
    if (ilosc === null || !czyPoprawnaLiczba(ilosc) || Number(ilosc) <= 0) {
      bledy.push($localize`Pozycja ${nr} — ilość musi być liczbą dodatnią.`);
    }
    for (const w of [p.cena, p.cenaZakupu, p.kosztMaterialow]) {
      if (!czyPoprawnaLiczba(w)) {
        bledy.push($localize`Pozycja ${nr} — kwoty muszą być liczbami.`);
        break;
      }
    }
  });
  for (const w of [
    s.pomniejszenieArt22p,
    s.pomniejszenieNieuregulowane,
    s.wskaznikKosztowUbocznychProc,
  ]) {
    if (!czyPoprawnaLiczba(w)) {
      bledy.push($localize`Pomniejszenia i wskaźnik muszą być liczbami.`);
      break;
    }
  }
  return bledy;
}

/** Które pola pozycji są wymagane przy wybranej metodzie wyceny (flagi ze słownika reguł, nie z kodu). */
export function wymaganiaMetody(
  metody: MetodaWyceny[],
  kod: string,
): { cenaZakupu: boolean; kosztMaterialow: boolean } {
  const m = metody.find((x) => x.kod === kod);
  return { cenaZakupu: !!m?.wymagaCenyZakupu, kosztMaterialow: !!m?.wymagaKosztuMaterialow };
}
