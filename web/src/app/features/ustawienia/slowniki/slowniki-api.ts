import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AkcjaZasobu, MetadanePola, OdpowiedzZAkcjami } from '../../../core/ui-engine/models';
import type { UkladModel } from '../../../core/uklady/uklad-model';
import type { PozycjaSlownikaWidok } from '../../../shared/ui/pola/pole-slownik';

/** Pozycja słownika (ADR-068): tekst domyślny, tłumaczenia `język → tekst`, etykieta w języku użytkownika. */
export interface PozycjaSlownika {
  kod: string;
  etykieta: string;
  etykietaTlumaczenia: Record<string, string>;
  etykietaWyswietlana: string;
  kolejnosc: number;
  aktywna: boolean;
  kolor: string | null;
  wartosc: string | null;
}

export interface Slownik {
  id: string | null;
  kod: string;
  nazwa: string;
  nazwaTlumaczenia: Record<string, string>;
  nazwaWyswietlana: string;
  opis: string | null;
  aktywny: boolean;
  wbudowany: boolean;
  liczbaPozycji: number;
  pozycje: PozycjaSlownika[];
}

export interface DanePozycji {
  kod?: string;
  etykieta: string;
  etykietaTlumaczenia?: Record<string, string> | null;
  kolor?: string | null;
  wartosc?: string | null;
}

/**
 * Ręczny klient `/api/v1/slowniki*` (wygenerowany klient NSwag nie jest jeszcze odświeżony o te trasy — BACKLOG O-28f-3).
 * Błędy HTTP propaguje do wywołującego (mapowanie przez `mapujProblem`).
 */
@Injectable({ providedIn: 'root' })
export class SlownikiApi {
  private readonly http = inject(HttpClient);
  private readonly baza = '/api/v1/slowniki';

  /** Słownik po kodzie: firmy (z identyfikatorem) albo wbudowany; `null`, gdy nie ma. */
  async poKodzie(kod: string): Promise<Slownik | null> {
    const lista = await firstValueFrom(
      this.http.get<{ items: Slownik[] }>(this.baza, { params: { q: kod } }),
    );
    return lista.items.find((s) => s.kod === kod) ?? null;
  }

  szczegoly(id: string): Promise<OdpowiedzZAkcjami<Slownik>> {
    return firstValueFrom(this.http.get<OdpowiedzZAkcjami<Slownik>>(`${this.baza}/${id}`));
  }

  metadaneFormularza(
    id: string | null,
  ): Promise<{ pola: MetadanePola[]; uklad?: { uklad: UkladModel } | null }> {
    return firstValueFrom(
      this.http.get<{ pola: MetadanePola[]; uklad?: { uklad: UkladModel } | null }>(
        `${this.baza}/metadane-formularza`,
        { params: id ? { id } : {} },
      ),
    );
  }

  utworz(dane: Record<string, unknown>): Promise<Slownik> {
    return firstValueFrom(this.http.post<Slownik>(this.baza, dane));
  }

  zmien(id: string, dane: Record<string, unknown>): Promise<Slownik> {
    return firstValueFrom(this.http.put<Slownik>(`${this.baza}/${id}`, dane));
  }

  dodajPozycje(id: string, dane: DanePozycji): Promise<Slownik> {
    return firstValueFrom(this.http.post<Slownik>(`${this.baza}/${id}/pozycje`, dane));
  }

  zmienPozycje(id: string, kod: string, dane: DanePozycji): Promise<Slownik> {
    return firstValueFrom(
      this.http.put<Slownik>(`${this.baza}/${id}/pozycje/${encodeURIComponent(kod)}`, dane),
    );
  }

  async przelaczPozycje(id: string, kod: string, aktywuj: boolean): Promise<void> {
    await firstValueFrom(
      this.http.post(
        `${this.baza}/${id}/pozycje/${encodeURIComponent(kod)}/${aktywuj ? 'aktywuj' : 'dezaktywuj'}`,
        null,
      ),
    );
  }

  ustawKolejnosc(id: string, kody: string[]): Promise<Slownik> {
    return firstValueFrom(this.http.put<Slownik>(`${this.baza}/${id}/kolejnosc`, { kody }));
  }

  pozycje(kod: string): Promise<PozycjaSlownikaWidok[]> {
    return firstValueFrom(
      this.http.get<PozycjaSlownikaWidok[]>(`${this.baza}/${encodeURIComponent(kod)}/pozycje`, {
        params: { wszystkie: 'true' },
      }),
    );
  }
}

/** Akcje obsługiwane przez ekran słownika (zapis formularza, dodawanie pozycji) — reszta `_actions` trafia do paska akcji. */
export const AKCJE_EKRANU_SLOWNIKA = new Set(['edytuj', 'dodaj-pozycje']);

export function akcjeDlaPaska(akcje: AkcjaZasobu[]): AkcjaZasobu[] {
  return akcje.filter((a) => !AKCJE_EKRANU_SLOWNIKA.has(a.id));
}
