import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { StronaKursorowa } from '../ui-engine/models';

const API = '/api/v1/wymiana';

export interface KolumnaWymiany {
  klucz: string;
  etykieta: string;
  typ: string;
  wymagane: boolean;
  tozsamosc: boolean;
  poleWlasne: boolean;
  opcje: string[] | null;
  podpowiedz: string | null;
}

export interface FiltrWymiany {
  nazwa: string;
  etykieta: string;
  typ: string;
  opcje: string[] | null;
}

export interface EncjaWymiany {
  kod: string;
  nazwa: string;
  import: boolean;
  eksport: boolean;
  pola: KolumnaWymiany[];
  filtry: FiltrWymiany[];
}

export interface FormatWymiany {
  kod: string;
  nazwa: string;
  odczyt: boolean;
  zapis: boolean;
  typTresci: string;
  rozszerzenie: string;
}

export interface KatalogWymiany {
  encje: EncjaWymiany[];
  formaty: FormatWymiany[];
  limity: {
    maksRozmiarBajtow: number;
    maksWierszy: number;
    maksWierszyEksportuSynchronicznego: number;
    separatory: string[];
    kodowania: string[];
  };
}

export interface OpcjeFormatu {
  separator: string;
  kodowanie: string;
  pominWierszy: number;
  maNaglowek: boolean;
  formatDaty: string;
  separatorDziesietny: string;
  arkusz: string | null;
}

export const OPCJE_DOMYSLNE: OpcjeFormatu = {
  separator: 'auto',
  kodowanie: 'auto',
  pominWierszy: 0,
  maNaglowek: true,
  formatDaty: 'yyyy-MM-dd',
  separatorDziesietny: ',',
  arkusz: null,
};

export interface ProfilWymiany {
  id: string;
  nazwa: string;
  encja: string;
  format: string;
  opcje: OpcjeFormatu;
  mapowanie: Record<string, string>;
  utworzonoO: string;
}

export interface RozpoznanyPlik {
  format: string;
  kodowanie: string | null;
  naglowki: string[];
  liczbaKolumn: number;
  liczbaWierszy: number;
  probka: (string | null)[][];
  sugerowaneMapowanie: Record<string, string>;
  encjaZPliku: string | null;
}

export interface BladWiersza {
  wiersz: number;
  pole: string | null;
  kod: string;
  komunikat: string;
}

export interface WierszPodgladu {
  wiersz: number;
  akcja: string;
  uwaga: string | null;
  wartosci: Record<string, string | null>;
}

export interface RaportImportu {
  encja: string;
  format: string;
  kodowanie: string | null;
  tryb: string;
  naglowki: string[];
  mapowanie: Record<string, string>;
  liczbaWierszy: number;
  nowe: number;
  aktualizacje: number;
  duplikatyWBazie: number;
  duplikatyWPliku: number;
  bledne: number;
  puste: number;
  bledy: BladWiersza[];
  bledyObciete: boolean;
  probka: WierszPodgladu[];
  ostrzezenia: string[];
  poprzedniImportId: string | null;
  moznaZatwierdzic: boolean;
}

export interface ImportWymiany {
  id: string;
  encja: string;
  format: string;
  nazwaPliku: string;
  tryb: string;
  wiersze: number;
  utworzono: number;
  zaktualizowano: number;
  pominieto: number;
  bledne: number;
  zaimportowanoO: string;
}

export interface ZatwierdzonyImportWymiany {
  import: ImportWymiany;
  powtorzony: boolean;
}

export interface ZadanieEksportu {
  id: string;
  encja: string;
  format: string;
  status: string;
  blad: string | null;
  wiersze: number | null;
  rozmiar: number | null;
  nazwaPliku: string | null;
  utworzonoO: string;
  zakonczonoO: string | null;
  wygasaO: string | null;
}

export interface DaneImportu {
  encja: string;
  format: string | null;
  plik: File;
  profilId?: string | null;
  opcje?: OpcjeFormatu | null;
  mapowanie?: Record<string, string> | null;
  tryb?: string;
  pominBledne?: boolean;
}

export interface KryteriaEksportu {
  encja: string;
  format: string;
  filtry?: Record<string, string> | null;
  kolumny?: string[] | null;
}

@Injectable({ providedIn: 'root' })
export class WymianaService {
  private readonly http = inject(HttpClient);

  katalog = () => firstValueFrom(this.http.get<KatalogWymiany>(`${API}/katalog`));

  profile = (encja?: string) =>
    firstValueFrom(
      this.http.get<ProfilWymiany[]>(`${API}/profile`, {
        params: encja ? new HttpParams().set('encja', encja) : undefined,
      }),
    );

  zapiszProfil = (
    dane: Pick<ProfilWymiany, 'nazwa' | 'encja' | 'format' | 'opcje' | 'mapowanie'>,
    id?: string,
  ) =>
    firstValueFrom(
      id
        ? this.http.put<ProfilWymiany>(`${API}/profile/${id}`, dane)
        : this.http.post<ProfilWymiany>(`${API}/profile`, dane),
    );

  usunProfil = (id: string) => firstValueFrom(this.http.delete<void>(`${API}/profile/${id}`));

  /** Pola tekstowe muszą poprzedzać plik (serwer czyta strumieniowo). */
  private formularz(d: DaneImportu): FormData {
    const f = new FormData();
    f.append('encja', d.encja);
    if (d.format) f.append('format', d.format);
    if (d.profilId) f.append('profilId', d.profilId);
    if (d.tryb) f.append('tryb', d.tryb);
    if (d.pominBledne) f.append('pominBledne', 'true');
    if (d.opcje) f.append('opcje', JSON.stringify(d.opcje));
    if (d.mapowanie && Object.keys(d.mapowanie).length > 0) {
      f.append('mapowanie', JSON.stringify(d.mapowanie));
    }
    f.append('plik', d.plik, d.plik.name);
    return f;
  }

  rozpoznaj = (d: DaneImportu) =>
    firstValueFrom(this.http.post<RozpoznanyPlik>(`${API}/import/rozpoznaj`, this.formularz(d)));

  podglad = (d: DaneImportu) =>
    firstValueFrom(this.http.post<RaportImportu>(`${API}/import/podglad`, this.formularz(d)));

  zatwierdz = (d: DaneImportu, kluczIdempotencji: string) =>
    firstValueFrom(
      this.http.post<ZatwierdzonyImportWymiany>(`${API}/import`, this.formularz(d), {
        headers: { 'Idempotency-Key': kluczIdempotencji },
      }),
    );

  importy = () => firstValueFrom(this.http.get<StronaKursorowa<ImportWymiany>>(`${API}/importy`));

  eksport = (k: KryteriaEksportu) =>
    firstValueFrom(
      this.http.post(`${API}/eksport`, k, { observe: 'response', responseType: 'blob' }),
    );

  zlecEksport = (k: KryteriaEksportu) =>
    firstValueFrom(this.http.post<ZadanieEksportu>(`${API}/eksport/zadania`, k));

  zadania = () =>
    firstValueFrom(this.http.get<StronaKursorowa<ZadanieEksportu>>(`${API}/eksport/zadania`));

  plikZadania = (id: string) =>
    firstValueFrom(
      this.http.get(`${API}/eksport/zadania/${id}/plik`, {
        observe: 'response',
        responseType: 'blob',
      }),
    );

  usunZadanie = (id: string) =>
    firstValueFrom(this.http.delete<void>(`${API}/eksport/zadania/${id}`));
}
