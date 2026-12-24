import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadaneListy } from '../ui-engine/models';

/** Zapisany dowód sprawdzenia kontrahenta w wykazie podatników VAT albo VIES. */
export interface Weryfikacja {
  id: string;
  rodzaj: string;
  identyfikator: string;
  rachunek: string | null;
  naDzien: string;
  wynik: string;
  kodStatusu: string | null;
  identyfikatorZapytania: string | null;
  zrodlo: string;
  nieaktualna: boolean;
  powod: string | null;
  wykonanoO: string;
}

/** Dane z wykazu podatników VAT do podpowiedzi w nowym kontrahencie. */
export interface PodmiotZWykazu {
  nip: string;
  znaleziony: boolean;
  nazwa: string | null;
  status: string | null;
  adres: string | null;
  naDzien: string;
  nieaktualne: boolean;
}

@Injectable({ providedIn: 'root' })
export class WeryfikacjeService {
  private readonly http = inject(HttpClient);

  metadane(): Promise<MetadaneListy> {
    return firstValueFrom(
      this.http.get<MetadaneListy>('/api/v1/kontrahenci/weryfikacje/metadane-listy'),
    );
  }

  historia(kontrahentId: string): Promise<Weryfikacja[]> {
    return firstValueFrom(
      this.http.get<Weryfikacja[]>(`/api/v1/kontrahenci/${kontrahentId}/weryfikacje`),
    );
  }

  rachunek(kontrahentId: string, rachunekId: string): Promise<Weryfikacja> {
    return firstValueFrom(
      this.http.post<Weryfikacja>(
        `/api/v1/kontrahenci/${kontrahentId}/rachunki/${rachunekId}/weryfikuj`,
        {},
      ),
    );
  }

  podmiot(nip: string): Promise<PodmiotZWykazu> {
    return firstValueFrom(
      this.http.get<PodmiotZWykazu>('/api/v1/weryfikacje/podmiot', { params: { nip } }),
    );
  }
}

/** Status rachunku wobec wykazu; nieznany kod pokazywany wprost. */
export function statusRachunku(kod: string): string {
  switch (kod) {
    case 'DoWeryfikacji':
      return $localize`niesprawdzony`;
    case 'NaWykazie':
      return $localize`w wykazie VAT`;
    case 'SpozaWykazu':
      return $localize`poza wykazem VAT`;
    case 'BezPodatnikaCzynnego':
      return $localize`kontrahent nie jest czynnym podatnikiem VAT`;
    default:
      return kod;
  }
}

export function statusPodatnika(kod: string): string {
  switch (kod) {
    case 'Czynny':
      return $localize`czynny podatnik VAT`;
    case 'Zwolniony':
      return $localize`zwolniony z VAT`;
    case 'Niezarejestrowany':
      return $localize`niezarejestrowany`;
    case 'NieFiguruje':
      return $localize`nie figuruje w wykazie`;
    default:
      return kod;
  }
}

export function opisRodzaju(kod: string): string {
  switch (kod) {
    case 'WykazStatus':
      return $localize`Status w wykazie VAT`;
    case 'WykazRachunek':
      return $localize`Rachunek w wykazie VAT`;
    case 'Vies':
      return $localize`Numer w VIES`;
    default:
      return kod;
  }
}

/** Brak odpowiedzi usługi nigdy nie może wyglądać jak wynik negatywny. */
export function opisWyniku(w: Weryfikacja): string {
  const wynik =
    w.wynik === 'Potwierdzony'
      ? $localize`Potwierdzony`
      : w.wynik === 'Niepotwierdzony'
        ? $localize`Niepotwierdzony`
        : $localize`Brak odpowiedzi`;
  const status = w.kodStatusu && w.wynik !== 'Nieustalony' ? statusPodatnika(w.kodStatusu) : null;
  const wiek = w.nieaktualna ? $localize`odpowiedź z wcześniejszego dnia` : null;
  const dodatki = [status, wiek].filter((x) => x !== null).join('; ');
  return dodatki ? `${wynik} (${dodatki})` : wynik;
}

export function opisZrodla(kod: string): string {
  switch (kod) {
    case 'Online':
      return $localize`zapytanie do usługi`;
    case 'Cache':
    case 'Offline':
      return $localize`odpowiedź zapamiętana`;
    case 'Brak':
      return '–';
    default:
      return kod;
  }
}
