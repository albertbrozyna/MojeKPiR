import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type PoziomPowiadomienia = 'Info' | 'Ostrzezenie' | 'Pilne';
export type TrybPoczty = 'Natychmiast' | 'Zestawienie';

export interface Powiadomienie {
  id: string;
  typ: string;
  tytul: string;
  tresc: string;
  poziom: PoziomPowiadomienia;
  link: string | null;
  utworzonoO: string;
  przeczytanoO: string | null;
  przeczytane: boolean;
}

export interface PreferencjePowiadomien {
  kanaly: string[];
  tryb: TrybPoczty;
  wyciszoneTypy: string[];
}

export interface KanalPowiadomien {
  kod: string;
  nazwa: string;
  obowiazkowy: boolean;
}

const API = '/api/v1/powiadomienia';

/** Skrzynka powiadomień zalogowanego użytkownika (ADR-057). Licznik nieprzeczytanych jest współdzielony z dzwonkiem w nagłówku. */
@Injectable({ providedIn: 'root' })
export class PowiadomieniaService {
  private readonly http = inject(HttpClient);

  readonly nieprzeczytane = signal(0);

  lista = (tylkoNieprzeczytane = false, limit = 50) => {
    let params = new HttpParams().set('limit', limit);
    if (tylkoNieprzeczytane) {
      params = params.set('tylkoNieprzeczytane', true);
    }
    return firstValueFrom(this.http.get<Powiadomienie[]>(API, { params }));
  };

  async odswiezLicznik(): Promise<number> {
    const n = await firstValueFrom(this.http.get<number>(`${API}/liczba-nieprzeczytanych`));
    this.nieprzeczytane.set(n);
    return n;
  }

  async przeczytane(id: string): Promise<Powiadomienie> {
    const p = await firstValueFrom(this.http.post<Powiadomienie>(`${API}/${id}/przeczytane`, {}));
    await this.odswiezLicznik();
    return p;
  }

  async wszystkiePrzeczytane(): Promise<number> {
    const n = await firstValueFrom(this.http.post<number>(`${API}/przeczytane`, {}));
    this.nieprzeczytane.set(0);
    return n;
  }

  async usun(id: string): Promise<void> {
    await firstValueFrom(this.http.delete(`${API}/${id}`));
    await this.odswiezLicznik();
  }

  kanaly = () => firstValueFrom(this.http.get<KanalPowiadomien[]>(`${API}/kanaly`));

  preferencje = () => firstValueFrom(this.http.get<PreferencjePowiadomien>(`${API}/preferencje`));

  ustawPreferencje = (dane: PreferencjePowiadomien) =>
    firstValueFrom(this.http.put<PreferencjePowiadomien>(`${API}/preferencje`, dane));
}
