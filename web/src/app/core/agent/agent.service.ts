import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface AgentStatus {
  wlaczony: boolean;
  dostawca: string | null;
  model: string | null;
  daneOpuszczajaSerwer: boolean;
  maksKrokowPlanu: number;
  maksZnakowWiadomosci: number;
}

export interface AgentWiadomosc {
  rola: string;
  tekst: string;
  kiedy: string;
  narzedzia: string[] | null;
}

export interface AgentKrok {
  n: number;
  narzedzie: string | null;
  argumenty: Record<string, unknown> | null;
  opis: string;
  efekt: string;
  reczny: boolean;
  powodReczny: string | null;
  odwracalny: boolean;
  zatwierdzony: boolean;
  status: string;
  http: number | null;
  blad: string | null;
  wynikCofniecia: string | null;
}

export interface AgentPlan {
  hash: string;
  wersja: number;
  podsumowanie: string;
  kroki: AgentKrok[];
  raportCofniecia: string | null;
}

export interface SesjaAgenta {
  id: string;
  tytul: string;
  status: string;
  utworzonoO: string;
  zmienionoO: string;
  wiadomosci: AgentWiadomosc[];
  plan: AgentPlan | null;
}

const API = '/api/v1/agent';

/** Agent AI (ADR-058): rozmowa, plan, zatwierdzanie kroków, wykonanie i potwierdzenie. Uprawnienia i reguły egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class AgentService {
  private readonly http = inject(HttpClient);

  status = () => firstValueFrom(this.http.get<AgentStatus>(`${API}/status`));

  utworz = () => firstValueFrom(this.http.post<SesjaAgenta>(`${API}/sesje`, {}));

  wyslij = (id: string, tekst: string) =>
    firstValueFrom(this.http.post<SesjaAgenta>(`${API}/sesje/${id}/wiadomosci`, { tekst }));

  edytujKrok = (id: string, planHash: string, n: number, argumenty: Record<string, unknown>) =>
    firstValueFrom(
      this.http.put<SesjaAgenta>(`${API}/sesje/${id}/plan/kroki/${n}`, { planHash, argumenty }),
    );

  zatwierdz = (id: string, planHash: string, kroki: number[]) =>
    firstValueFrom(
      this.http.post<SesjaAgenta>(`${API}/sesje/${id}/zatwierdz`, { planHash, kroki }),
    );

  wykonaj = (id: string) =>
    firstValueFrom(this.http.post<SesjaAgenta>(`${API}/sesje/${id}/wykonaj`, {}));

  potwierdz = (id: string) =>
    firstValueFrom(this.http.post<SesjaAgenta>(`${API}/sesje/${id}/potwierdz`, {}));

  odrzuc = (id: string) =>
    firstValueFrom(this.http.post<SesjaAgenta>(`${API}/sesje/${id}/odrzuc`, {}));

  anuluj = (id: string) =>
    firstValueFrom(this.http.post<SesjaAgenta>(`${API}/sesje/${id}/anuluj`, {}));
}
