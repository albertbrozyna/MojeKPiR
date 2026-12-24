import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

const API = '/api/v1/kpir/autoksiegowanie';

export type StatusAutoksiegowania = 'WpisUtworzony' | 'Pominiety' | 'Odrzucony';

/** Wpis rejestru auto-księgowania (AutoksiegowanieDto, ADR-074); daty jako ISO. */
export interface Autoksiegowanie {
  id: string;
  dokumentId: string;
  regula: string;
  status: StatusAutoksiegowania;
  kodPowodu: string | null;
  wpisId: string | null;
  /** Adres ekranu zapisu: w księdze albo w ewidencji przychodów. */
  link: string | null;
  dataZdarzenia: string | null;
  liczbaProb: number;
  utworzonoO: string;
  zmienionoO: string;
}

@Injectable({ providedIn: 'root' })
export class AutoksiegowanieService {
  private readonly http = inject(HttpClient);

  lista(status?: StatusAutoksiegowania | '', limit?: number): Promise<Autoksiegowanie[]> {
    let params = new HttpParams();
    if (status) {
      params = params.set('status', status);
    }
    if (limit) {
      params = params.set('limit', limit);
    }
    return firstValueFrom(this.http.get<Autoksiegowanie[]>(API, { params }));
  }

  ponow(id: string): Promise<Autoksiegowanie> {
    return firstValueFrom(this.http.post<Autoksiegowanie>(`${API}/${id}/ponow`, null));
  }
}
