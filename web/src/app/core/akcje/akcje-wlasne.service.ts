import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface AkcjaWlasna {
  id: string;
  typZasobu: string;
  kod: string;
  etykieta: string;
  typHandlera: string;
  konfiguracja: Record<string, string>;
  wlaczona: boolean;
  maSekret: boolean;
}

/** Odpowiedź utworzenia/rotacji: sekret podpisu jest zwracany wyłącznie raz. */
export interface AkcjaWlasnaZSekretem {
  akcja: AkcjaWlasna;
  sekret: string | null;
}

export interface DaneAkcjiWlasnej {
  typZasobu: string;
  kod: string;
  etykieta: string;
  typHandlera: string;
  konfiguracja: Record<string, string>;
  wlaczona: boolean;
}

const API = '/api/v1/akcje/wlasne';

/** Akcje własne (webhook) — CRUD i rotacja sekretu (ADR-047). Autoryzację, allowlistę hostów i walidację egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class AkcjeWlasneService {
  private readonly http = inject(HttpClient);

  lista = (typZasobu?: string) =>
    firstValueFrom(
      this.http.get<AkcjaWlasna[]>(API, {
        params: typZasobu ? new HttpParams().set('typZasobu', typZasobu) : undefined,
      }),
    );

  utworz = (dane: DaneAkcjiWlasnej) =>
    firstValueFrom(this.http.post<AkcjaWlasnaZSekretem>(API, dane));

  zmien = (id: string, dane: DaneAkcjiWlasnej) =>
    firstValueFrom(this.http.put<AkcjaWlasna>(`${API}/${id}`, dane));

  usun = (id: string) => firstValueFrom(this.http.delete(`${API}/${id}`));

  rotujSekret = (id: string) =>
    firstValueFrom(this.http.post<AkcjaWlasnaZSekretem>(`${API}/${id}/rotacja-sekretu`, {}));
}
