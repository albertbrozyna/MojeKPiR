import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { StronaKursorowa } from '../ui-engine/models';

const API = '/api/v1/wyciagi';

export interface ParserWyciagu {
  kod: string;
  nazwa: string;
  wymagaProfilu: boolean;
}

export interface MapowanieCsv {
  separator: string;
  kodowanie: string;
  pominWierszy: number;
  maNaglowek: boolean;
  formatDaty: string;
  separatorDziesietny: string;
  kolumnaDataKsiegowania: string;
  kolumnaDataOperacji: string | null;
  kolumnaKwota: string | null;
  kolumnaObciazenia: string | null;
  kolumnaUznania: string | null;
  kolumnaWaluta: string | null;
  kolumnaKontrahent: string | null;
  kolumnaIban: string | null;
  kolumnyTytulu: string[];
  kolumnaReferencja: string | null;
  kolumnaSaldo: string | null;
}

export interface ProfilCsv {
  id: string;
  nazwa: string;
  mapowanie: MapowanieCsv;
  utworzonoO: string;
}

export interface PodgladTransakcji {
  lp: number;
  dataKsiegowania: string;
  dataOperacji: string | null;
  kwota: string;
  waluta: string;
  kontrahentNazwa: string | null;
  kontrahentIbanMaskowany: string | null;
  tytul: string | null;
  referencja: string | null;
  saldoPo: string | null;
  duplikat: boolean;
}

export interface PodgladImportu {
  parser: string;
  waluta: string;
  okresOd: string;
  okresDo: string;
  saldoPoczatkowe: string | null;
  saldoKoncowe: string | null;
  liczbaTransakcji: number;
  liczbaNowych: number;
  liczbaDuplikatow: number;
  sumaUznan: string;
  sumaObciazen: string;
  istniejacyImportId: string | null;
  ostrzezenia: string[];
  transakcje: PodgladTransakcji[];
  obcieto: boolean;
}

export interface ImportWyciagu {
  id: string;
  rachunekFirmyId: string;
  parser: string;
  nazwaPliku: string;
  zalacznikId: string | null;
  waluta: string;
  okresOd: string;
  okresDo: string;
  liczbaTransakcji: number;
  liczbaPominietychDuplikatow: number;
  zaimportowanoO: string;
}

export interface ZatwierdzonyImport {
  import: ImportWyciagu;
  powtorzony: boolean;
  ostrzezenia: string[];
  uwagaZalacznik: string | null;
}

export interface TransakcjaBankowa {
  id: string;
  importId: string;
  rachunekFirmyId: string;
  lp: number;
  dataKsiegowania: string;
  dataOperacji: string | null;
  kwota: string;
  waluta: string;
  kontrahentNazwa: string | null;
  kontrahentIbanMaskowany: string | null;
  tytul: string | null;
  referencja: string | null;
  saldoPo: string | null;
  /** Nowa, Dopasowana albo Zignorowana (11b-2). */
  stan?: string;
  powodPominiecia?: string | null;
}

export interface RachunekFirmy {
  id: string;
  ibanMaskowany: string;
  nazwaBanku: string | null;
  waluta: string;
}

export interface DaneImportuPliku {
  rachunekId: string;
  parser: string | null;
  profilId: string | null;
  plik: File;
  potwierdzOstrzezenia?: boolean;
}

export interface FiltrTransakcji {
  rachunekFirmyId?: string;
  dataOd?: string;
  dataDo?: string;
  kwotaOd?: string;
  kwotaDo?: string;
  kierunek?: string;
  q?: string;
  iban?: string;
  kursor?: string;
}

@Injectable({ providedIn: 'root' })
export class WyciagiService {
  private readonly http = inject(HttpClient);

  parsery = () => firstValueFrom(this.http.get<ParserWyciagu[]>(`${API}/parsery`));

  rachunki = () => firstValueFrom(this.http.get<RachunekFirmy[]>('/api/v1/firma/rachunki'));

  profile = () => firstValueFrom(this.http.get<ProfilCsv[]>(`${API}/profile-csv`));

  zapiszProfil = (nazwa: string, mapowanie: MapowanieCsv, id?: string) =>
    firstValueFrom(
      id
        ? this.http.put<ProfilCsv>(`${API}/profile-csv/${id}`, { nazwa, mapowanie })
        : this.http.post<ProfilCsv>(`${API}/profile-csv`, { nazwa, mapowanie }),
    );

  usunProfil = (id: string) => firstValueFrom(this.http.delete<void>(`${API}/profile-csv/${id}`));

  /** Pola tekstowe muszą poprzedzać plik (serwer czyta strumieniowo). */
  private formularz(d: DaneImportuPliku): FormData {
    const f = new FormData();
    f.append('rachunekId', d.rachunekId);
    if (d.parser) f.append('parser', d.parser);
    if (d.profilId) f.append('profilId', d.profilId);
    if (d.potwierdzOstrzezenia) f.append('potwierdzOstrzezenia', 'true');
    f.append('plik', d.plik, d.plik.name);
    return f;
  }

  podglad = (d: DaneImportuPliku) =>
    firstValueFrom(this.http.post<PodgladImportu>(`${API}/podglad`, this.formularz(d)));

  zatwierdz = (d: DaneImportuPliku) =>
    firstValueFrom(this.http.post<ZatwierdzonyImport>(API, this.formularz(d)));

  importy = (rachunekId?: string) =>
    firstValueFrom(
      this.http.get<StronaKursorowa<ImportWyciagu>>(API, {
        params: rachunekId ? new HttpParams().set('rachunekId', rachunekId) : undefined,
      }),
    );

  wycofaj = (id: string) => firstValueFrom(this.http.delete<void>(`${API}/${id}`));

  transakcje = (f: FiltrTransakcji) => {
    let params = new HttpParams().set('limit', 50);
    for (const [k, v] of Object.entries(f)) {
      if (v) params = params.set(k, v);
    }
    return firstValueFrom(
      this.http.get<StronaKursorowa<TransakcjaBankowa>>(`${API}/transakcje`, { params }),
    );
  };
}
