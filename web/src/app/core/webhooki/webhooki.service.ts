import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface Webhook {
  id: string;
  nazwa: string;
  url: string;
  typyZdarzen: string[];
  aktywna: boolean;
  utworzonoO: string;
  sekretZmienionoO: string;
}

/** Odpowiedź utworzenia/rotacji: sekret podpisu jest zwracany wyłącznie raz. */
export interface WebhookZSekretem {
  subskrypcja: Webhook;
  sekret: string;
}

export interface DaneWebhooka {
  nazwa: string;
  url: string;
  typyZdarzen: string[];
  aktywna: boolean;
}

export type StatusDostawy = 'Oczekuje' | 'Ponawianie' | 'Dostarczona' | 'Niepowodzenie' | 'Martwa';

export interface DostawaWebhooka {
  id: string;
  subskrypcjaId: string;
  typZdarzenia: string;
  status: StatusDostawy;
  proby: number;
  kodHttp: number | null;
  odpowiedz: string | null;
  test: boolean;
  utworzonoO: string;
  ostatniaProbaO: string | null;
  dostarczonoO: string | null;
}

const API = '/api/v1/webhooki';

/** Webhooki wychodzące firmy (ADR-055): subskrypcje, test-ping, rotacja sekretu i dziennik dostaw. Autoryzację i walidację egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class WebhookiService {
  private readonly http = inject(HttpClient);

  typyZdarzen = () => firstValueFrom(this.http.get<string[]>(`${API}/typy-zdarzen`));

  lista = () => firstValueFrom(this.http.get<Webhook[]>(API));

  utworz = (dane: DaneWebhooka) => firstValueFrom(this.http.post<WebhookZSekretem>(API, dane));

  zmien = (id: string, dane: DaneWebhooka) =>
    firstValueFrom(this.http.put<Webhook>(`${API}/${id}`, dane));

  usun = (id: string) => firstValueFrom(this.http.delete(`${API}/${id}`));

  rotujSekret = (id: string) =>
    firstValueFrom(this.http.post<WebhookZSekretem>(`${API}/${id}/rotacja-sekretu`, {}));

  ping = (id: string) => firstValueFrom(this.http.post<DostawaWebhooka>(`${API}/${id}/ping`, {}));

  dostawy = (id: string, status?: StatusDostawy) =>
    firstValueFrom(
      this.http.get<DostawaWebhooka[]>(`${API}/${id}/dostawy`, {
        params: status ? new HttpParams().set('status', status) : undefined,
      }),
    );

  ponow = (id: string, dostawaId: string) =>
    firstValueFrom(this.http.post<DostawaWebhooka>(`${API}/${id}/dostawy/${dostawaId}/ponow`, {}));
}
