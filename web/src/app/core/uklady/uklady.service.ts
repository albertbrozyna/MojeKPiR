import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { PoleKatalogu, UkladModel, UkladZastosowany } from './uklad-model';

export type ZakresUkladu = 'firma' | 'ja';

export interface UkladRozwiazany {
  zasob: string;
  rodzaj: 'formularz' | 'lista';
  uklad: UkladZastosowany | null;
  pola: PoleKatalogu[];
}

export interface UkladDto {
  id: string;
  zasob: string;
  zakres: ZakresUkladu;
  nazwa: string;
  aktywny: boolean;
  wersja: number;
  wersjaSchematu: number;
  uklad: UkladModel;
  utworzonoO: string;
  zmienionoO: string;
}

export interface WersjaUkladu {
  numer: number;
  nazwa: string;
  autor: string | null;
  powod: string;
  utworzonoO: string;
  uklad: UkladModel;
}

const BAZA = '/api/v1/uklady';

/** Klient API układów interfejsu (ADR-062). Układ jest wyłącznie prezentacją — uprawnienia egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class UkladyService {
  private readonly http = inject(HttpClient);

  rozwiaz(zasob: string): Promise<UkladRozwiazany> {
    return firstValueFrom(
      this.http.get<UkladRozwiazany>(`${BAZA}/rozwiaz`, { params: new HttpParams().set('zasob', zasob) }),
    );
  }

  uprawnienia(): Promise<string[]> {
    return firstValueFrom(this.http.get<string[]>('/api/v1/me/uprawnienia'));
  }

  lista(zasob: string): Promise<UkladDto[]> {
    return firstValueFrom(this.http.get<UkladDto[]>(BAZA, { params: new HttpParams().set('zasob', zasob) }));
  }

  utworz(zasob: string, zakres: ZakresUkladu, nazwa: string, uklad: UkladModel, aktywuj = true): Promise<UkladDto> {
    return firstValueFrom(this.http.post<UkladDto>(BAZA, { zasob, zakres, nazwa, uklad, aktywuj }));
  }

  zmien(id: string, nazwa: string, uklad: UkladModel, oczekiwanaWersja: number): Promise<UkladDto> {
    return firstValueFrom(this.http.put<UkladDto>(`${BAZA}/${id}`, { nazwa, uklad, oczekiwanaWersja }));
  }

  aktywuj(id: string): Promise<UkladDto> {
    return firstValueFrom(this.http.post<UkladDto>(`${BAZA}/${id}/aktywuj`, {}));
  }

  resetuj(zasob: string, zakres: ZakresUkladu): Promise<void> {
    return firstValueFrom(this.http.post<void>(`${BAZA}/resetuj`, { zasob, zakres }));
  }

  historia(id: string): Promise<WersjaUkladu[]> {
    return firstValueFrom(this.http.get<WersjaUkladu[]>(`${BAZA}/${id}/historia`));
  }

  przywroc(id: string, numer: number): Promise<UkladDto> {
    return firstValueFrom(this.http.post<UkladDto>(`${BAZA}/${id}/przywroc`, { numer }));
  }

  udostepnij(id: string, aktywuj = true): Promise<UkladDto> {
    return firstValueFrom(this.http.post<UkladDto>(`${BAZA}/${id}/udostepnij-firmie`, { aktywuj }));
  }

  usun(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${BAZA}/${id}`));
  }
}
