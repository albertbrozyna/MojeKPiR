import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadanePola, OdpowiedzZAkcjami } from '../ui-engine/models';
import { UkladZastosowany } from '../uklady/uklad-model';

const API = '/api/v1/kpir/jpk';
const API_V7 = '/api/v1/jpk/v7';
const API_ST = '/api/v1/jpk/st';
const API_EWP = '/api/v1/jpk/ewp';

export type StatusPlikuJpk = 'Wygenerowany' | 'Zatwierdzony' | 'Wyslany' | 'Zastapiony';

/** Cel złożenia (element CelZlozenia schematu): 0 na żądanie, 1 złożenie, 2 korekta. */
export type CelZlozenia = 0 | 1 | 2;

export interface PlikJpk {
  id: string;
  rodzaj: string;
  kodSystemowy: string;
  celZlozenia: number;
  dataOd: string;
  dataDo: string;
  rok: number;
  status: StatusPlikuJpk;
  sha256: string;
  rozmiarBajtow: number;
  liczbaWierszy: number;
  sumaPrzychodow: string;
  ostrzezenia: string[];
  wygenerowanoO: string;
  zatwierdzonoO: string | null;
  wyslanoO: string | null;
  dataWyslania: string | null;
  numerReferencyjny: string | null;
  zastapionoO: string | null;
}

export interface PodatnikJpk {
  imiePierwsze: string | null;
  nazwisko: string | null;
  dataUrodzenia: string | null;
  kodUrzedu: string | null;
  kasowyPit: boolean;
}

export interface ZlecenieJpk {
  celZlozenia: CelZlozenia;
  rok: number | null;
  dataOd: string | null;
  dataDo: string | null;
  podatnik: PodatnikJpk | null;
  wynagrodzeniaWNaturze: string | null;
}

/** Metadane formularza generowania JPK_PKPIR (pola `podatnik.*` zagnieżdżone) z układem (ADR-044, ADR-062). */
export interface MetadaneGenerowaniaJpk {
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
  /** Profil firmy ma komplet danych podatnika — pola `podatnik.*` są pominięte. */
  danePodatnikaZProfilu?: boolean;
}

export interface WynikGenerowania {
  plik: PlikJpk;
  ostrzezenia: string[];
}

export interface BladSchematu {
  linia: number;
  pozycja: number;
  wiersz: number | null;
  komunikat: string;
}

export interface WynikWalidacji {
  id: string;
  poprawny: boolean;
  bledy: BladSchematu[];
  skrotZgodny: boolean;
}

export interface PobranyPlik {
  blob: Blob;
  nazwa: string;
}

/** Nazwa pliku z nagłówka Content-Disposition (filename*=UTF-8'' lub filename=); fallback na nazwę domyślną. */
export function nazwaZNaglowka(naglowek: string | null, domyslna: string): string {
  if (!naglowek) {
    return domyslna;
  }
  const rozszerzona = /filename\*=UTF-8''([^;]+)/i.exec(naglowek);
  if (rozszerzona) {
    try {
      return decodeURIComponent(rozszerzona[1] ?? domyslna);
    } catch {
      return domyslna;
    }
  }
  const zwykla = /filename="?([^";]+)"?/i.exec(naglowek);
  return zwykla?.[1] ?? domyslna;
}

/** Klient API plików JPK_PKPIR (`/api/v1/kpir/jpk/*`). */
@Injectable({ providedIn: 'root' })
export class JpkService {
  private readonly http = inject(HttpClient);

  lista(rok?: number | null, rodzaj?: string | null): Promise<PlikJpk[]> {
    let params = new HttpParams();
    if (rok) {
      params = params.set('rok', rok);
    }
    if (rodzaj) {
      params = params.set('rodzaj', rodzaj);
    }
    return firstValueFrom(this.http.get<PlikJpk[]>(API, { params }));
  }

  pobierz(id: string): Promise<PlikJpk> {
    return firstValueFrom(this.http.get<PlikJpk>(`${API}/${id}`));
  }

  /** Plik razem z akcjami dostępnymi wg stanu i uprawnień (`_actions`, ADR-047). */
  zAkcjami(id: string): Promise<OdpowiedzZAkcjami<PlikJpk>> {
    return firstValueFrom(this.http.get<OdpowiedzZAkcjami<PlikJpk>>(`${API}/${id}/akcje`));
  }

  metadaneGenerowania(): Promise<MetadaneGenerowaniaJpk> {
    return firstValueFrom(this.http.get<MetadaneGenerowaniaJpk>(`${API}/metadane-generowania`));
  }

  generuj(zlecenie: ZlecenieJpk | Record<string, unknown>): Promise<WynikGenerowania> {
    return firstValueFrom(
      this.http.post<WynikGenerowania>(`${API}/pkpir`, zlecenie, {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  metadaneGenerowaniaV7(): Promise<MetadaneGenerowaniaJpk> {
    return firstValueFrom(this.http.get<MetadaneGenerowaniaJpk>(`${API_V7}/metadane-generowania`));
  }

  /** JPK_V7M albo JPK_V7K — odmianę ustala serwer wg okresu rozliczania VAT. */
  generujV7(zlecenie: Record<string, unknown>): Promise<WynikGenerowania> {
    return firstValueFrom(
      this.http.post<WynikGenerowania>(API_V7, zlecenie, {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  metadaneGenerowaniaSt(): Promise<MetadaneGenerowaniaJpk> {
    return firstValueFrom(this.http.get<MetadaneGenerowaniaJpk>(`${API_ST}/metadane-generowania`));
  }

  /** JPK_ST z ewidencji środków trwałych i WNiP. */
  generujSt(zlecenie: Record<string, unknown>): Promise<WynikGenerowania> {
    return firstValueFrom(
      this.http.post<WynikGenerowania>(API_ST, zlecenie, {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  metadaneGenerowaniaEwp(): Promise<MetadaneGenerowaniaJpk> {
    return firstValueFrom(this.http.get<MetadaneGenerowaniaJpk>(`${API_EWP}/metadane-generowania`));
  }

  /** JPK_EWP z ewidencji przychodów ryczałtowca. */
  generujEwp(zlecenie: Record<string, unknown>): Promise<WynikGenerowania> {
    return firstValueFrom(
      this.http.post<WynikGenerowania>(API_EWP, zlecenie, {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  waliduj(id: string): Promise<WynikWalidacji> {
    return firstValueFrom(this.http.get<WynikWalidacji>(`${API}/${id}/walidacja`));
  }

  async pobierzTresc(id: string): Promise<PobranyPlik> {
    const odp = await firstValueFrom(
      this.http.get(`${API}/${id}/plik`, { observe: 'response', responseType: 'blob' }),
    );
    return {
      blob: odp.body as Blob,
      nazwa: nazwaZNaglowka(odp.headers.get('Content-Disposition'), `JPK_${id}.xml`),
    };
  }

  zatwierdz(id: string): Promise<PlikJpk> {
    return firstValueFrom(this.http.post<PlikJpk>(`${API}/${id}/zatwierdz`, null));
  }

  oznaczWyslany(
    id: string,
    dataWyslania: string,
    numerReferencyjny: string | null,
  ): Promise<PlikJpk> {
    return firstValueFrom(
      this.http.post<PlikJpk>(`${API}/${id}/oznacz-wyslany`, { dataWyslania, numerReferencyjny }),
    );
  }
}
