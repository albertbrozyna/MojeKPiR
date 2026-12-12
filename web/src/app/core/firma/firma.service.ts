import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface Ulga {
  id: string;
  rodzaj: string;
  nazwa: string;
  od: string;
  do: string | null;
}

export interface Strata {
  rok: number;
  kwota: string;
  odliczono: string;
}

/** Kwoty jako teksty (`"123.45"`), zawsze PLN — bez konwersji na liczby (ADR-043). */
export interface WartosciStanu {
  przychodNarastajaco: string;
  kosztyNarastajaco: string;
  remanentPoczatkowy: string;
  zaliczkiPitZaplacone: string;
  nadwyzkaVatDoPrzeniesienia: string;
  skladkiSpoleczneZaplacone: string;
  skladkiZdrowotneZaplacone: string;
  straty: Strata[];
  uwagi: string | null;
}

export interface StanPoczatkowy {
  rok: number;
  status: 'Roboczy' | 'Zatwierdzony';
  wartosci: WartosciStanu;
  liczbaKorekt: number;
  ostatniaKorektaPowod: string | null;
}

const BAZA = '/api/v1/firma';

export interface RodzajUlgi {
  kod: string;
  nazwa: string;
}

/** Klient API ulg firmy i stanu początkowego (endpointy `firma/ulgi`, `firma/stan-poczatkowy`). */
@Injectable({ providedIn: 'root' })
export class FirmaService {
  private readonly http = inject(HttpClient);

  listaRodzajowUlg(): Promise<RodzajUlgi[]> {
    return firstValueFrom(this.http.get<RodzajUlgi[]>(`${BAZA}/ulgi/rodzaje`));
  }

  listaUlg(): Promise<Ulga[]> {
    return firstValueFrom(this.http.get<Ulga[]>(`${BAZA}/ulgi`));
  }

  dodajUlge(rodzaj: string, od: string, doDnia: string | null): Promise<Ulga> {
    return firstValueFrom(this.http.post<Ulga>(`${BAZA}/ulgi`, { rodzaj, od, do: doDnia }));
  }

  zakonczUlge(id: string, doDnia: string): Promise<void> {
    return firstValueFrom(this.http.post<void>(`${BAZA}/ulgi/${id}/zakoncz`, { do: doDnia }));
  }

  /** Zwraca `null`, gdy stan początkowy nie istnieje (404). */
  async pobierzStan(rok?: number): Promise<StanPoczatkowy | null> {
    let params = new HttpParams();
    if (rok !== undefined) {
      params = params.set('rok', rok);
    }
    try {
      return await firstValueFrom(
        this.http.get<StanPoczatkowy>(`${BAZA}/stan-poczatkowy`, { params }),
      );
    } catch (err) {
      if (err instanceof HttpErrorResponse && err.status === 404) {
        return null;
      }
      throw err;
    }
  }

  zapiszStan(rok: number, wartosci: WartosciStanu): Promise<StanPoczatkowy> {
    return firstValueFrom(
      this.http.put<StanPoczatkowy>(`${BAZA}/stan-poczatkowy`, { rok, wartosci }),
    );
  }

  zatwierdzStan(rok: number): Promise<StanPoczatkowy> {
    return firstValueFrom(
      this.http.post<StanPoczatkowy>(`${BAZA}/stan-poczatkowy/zatwierdz`, null, {
        params: new HttpParams().set('rok', rok),
      }),
    );
  }

  korygujStan(rok: number, wartosci: WartosciStanu, powod: string): Promise<StanPoczatkowy> {
    return firstValueFrom(
      this.http.post<StanPoczatkowy>(`${BAZA}/stan-poczatkowy/korekta`, { rok, wartosci, powod }),
    );
  }
}

/** Normalizuje kwotę z pola tekstowego (przecinek → kropka); `null`, gdy format niepoprawny. */
export function normalizujKwote(wejscie: string): string | null {
  const t = wejscie.trim().replace(',', '.');
  return /^-?\d+(\.\d{1,2})?$/.test(t) ? t : null;
}
