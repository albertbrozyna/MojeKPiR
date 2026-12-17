import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadanePola } from '../ui-engine/models';
import { UkladModel } from '../uklady/uklad-model';

/** Ekran dodatku z rejestru (ADR-069): renderowany ogólną trasą `/dodatki/:dodatek/:ekran` z metadanych, bez kompilacji SPA. */
export interface EkranDodatku {
  dodatek: string;
  ekran: string;
  rodzaj: 'lista' | 'formularz';
  tytul: string;
  sciezka: string;
  daneUrl: string;
  metadaneUrl: string;
  zasobUkladu: string;
  ekranFormularza: string | null;
  ekranListy: string | null;
  mozeZapisywac: boolean;
}

export interface MetadaneFormularzaDodatku {
  ekran: EkranDodatku;
  pola: MetadanePola[];
  uklad?: { uklad: UkladModel } | null;
}

export interface EkranDodatkuAdmin {
  ekran: string;
  rodzaj: string;
  tytul: string;
  uprawnienie: string;
  uprawnienieZapisu: string | null;
  sciezka: string;
}

export interface Dodatek {
  katalog: string;
  id: string | null;
  nazwa: string | null;
  wersja: string | null;
  kontraktMin: string | null;
  kontraktMax: string | null;
  zaladowany: boolean;
  powodPominiecia: string | null;
  uprawnienia: string[];
  sha256: string | null;
  sha256WManifescie: boolean;
  ekrany: EkranDodatkuAdmin[];
}

export interface OdrzuconyEkran {
  dodatek: string;
  ekran: string | null;
  powod: string;
}

export interface DodatkiInstancji {
  wersjaKontraktu: string;
  dodatki: Dodatek[];
  odrzuconeEkrany: OdrzuconyEkran[];
}

const API = '/api/v1';

/** Rejestr ekranów dodatków (filtr uprawnień po stronie serwera) i lista dodatków instancji (administrator instancji). */
@Injectable({ providedIn: 'root' })
export class DodatkiService {
  private readonly http = inject(HttpClient);

  ekrany = () => firstValueFrom(this.http.get<EkranDodatku[]>(`${API}/dodatki/ekrany`));

  metadaneFormularza = (ekran: EkranDodatku) =>
    firstValueFrom(this.http.get<MetadaneFormularzaDodatku>(ekran.metadaneUrl));

  rekord = (ekran: EkranDodatku, id: string) =>
    firstValueFrom(
      this.http.get<Record<string, unknown>>(`${ekran.daneUrl}/${encodeURIComponent(id)}`),
    );

  utworz = (ekran: EkranDodatku, dane: Record<string, unknown>) =>
    firstValueFrom(
      this.http.post<{ id: string }>(ekran.daneUrl, dane, {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );

  zmien = (ekran: EkranDodatku, id: string, dane: Record<string, unknown>) =>
    firstValueFrom(
      this.http.put<Record<string, unknown>>(`${ekran.daneUrl}/${encodeURIComponent(id)}`, dane),
    );

  usun = (ekran: EkranDodatku, id: string) =>
    firstValueFrom(this.http.delete(`${ekran.daneUrl}/${encodeURIComponent(id)}`));

  dodatkiInstancji = () => firstValueFrom(this.http.get<DodatkiInstancji>(`${API}/dodatki`));
}
