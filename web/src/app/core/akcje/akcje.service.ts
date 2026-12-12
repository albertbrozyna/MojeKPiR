import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type ZakresDostosowania = 'firma' | 'ja';

export interface AkcjaKatalogu {
  kod: string;
  etykieta: string;
  wymaganeUprawnienie: string | null;
  zrodlo: 'wbudowana' | 'wlasna';
}
export interface TypZasobuAkcji {
  kod: string;
  nazwa: string;
  akcje: AkcjaKatalogu[];
}
export interface DaneDostosowania {
  ukryta: boolean;
  etykieta: string | null;
  kolejnosc: number | null;
  grupa: string | null;
  ikona: string | null;
  potwierdzenie: string | null;
  skrot: string | null;
  styl: string | null;
}
export interface DostosowanieAkcji extends DaneDostosowania {
  id: string;
  zakres: ZakresDostosowania;
  typZasobu: string;
  kodAkcji: string;
}

export const STYLE_AKCJI = [
  'default',
  'primary',
  'secondary',
  'success',
  'warning',
  'danger',
] as const;

const API = '/api/v1/akcje';

/** Katalog akcji i dostosowania przycisków (ADR-047). Autoryzację i walidację egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class AkcjeService {
  private readonly http = inject(HttpClient);

  katalog = () => firstValueFrom(this.http.get<TypZasobuAkcji[]>(`${API}/katalog`));

  dostosowania = (typZasobu: string) =>
    firstValueFrom(
      this.http.get<DostosowanieAkcji[]>(`${API}/dostosowania`, {
        params: new HttpParams().set('typZasobu', typZasobu),
      }),
    );

  utworz = (
    zakres: ZakresDostosowania,
    typZasobu: string,
    kodAkcji: string,
    dane: DaneDostosowania,
  ) =>
    firstValueFrom(
      this.http.post<DostosowanieAkcji>(`${API}/dostosowania`, {
        zakres,
        typZasobu,
        kodAkcji,
        dane,
      }),
    );

  zmien = (id: string, dane: DaneDostosowania) =>
    firstValueFrom(this.http.put<DostosowanieAkcji>(`${API}/dostosowania/${id}`, dane));

  usun = (id: string) => firstValueFrom(this.http.delete(`${API}/dostosowania/${id}`));
}
