import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadanePola, OdpowiedzZAkcjami } from '../ui-engine/models';
import { UkladZastosowany } from '../uklady/uklad-model';

const API = '/api/v1/kpir';

export type StatusSpisu = 'Roboczy' | 'Zatwierdzony';

export interface SpisPodsumowanie {
  id: string;
  przyczyna: string;
  przyczynaEtykieta: string;
  dataSpisu: string;
  status: StatusSpisu;
  liczbaPozycji: number;
  wartoscSpisu: string;
  wpisKpirId: string | null;
}

export interface PozycjaSpisu {
  lp: number;
  opis: string;
  jednostkaMiary: string;
  ilosc: string;
  cena: string | null;
  cenaWyceny: string | null;
  wartosc: string;
  obcy: boolean;
  wlasciciel: string | null;
  pozaZakladem: boolean;
  metodaWyceny: string | null;
  cenaZakupu: string | null;
  kosztMaterialow: string | null;
}

export interface Spis {
  id: string;
  przyczyna: string;
  przyczynaEtykieta: string;
  dataSpisu: string;
  rok: number;
  wlasciciel: string;
  status: StatusSpisu;
  pozycje: PozycjaSpisu[];
  wskaznikKosztowUbocznychProc: string | null;
  wartoscPozycji: string;
  pomniejszenieArt22p: string;
  pomniejszenieNieuregulowane: string;
  wartoscSpisu: string;
  uwagi: string | null;
  dataZakonczenia: string | null;
  dataWyceny: string | null;
  terminWyceny: string | null;
  wpisKpirId: string | null;
  klauzula: string;
  ostrzezenieDaty?: string | null;
}

export interface MetodaWyceny {
  kod: string;
  etykieta: string;
  jednostka: string;
  wymagaCenyZakupu: boolean;
  wymagaKosztuMaterialow: boolean;
  stosujWskaznikKosztowUbocznych: boolean;
}

export interface DanePozycjiSpisu {
  opis: string | null;
  jednostkaMiary: string | null;
  ilosc: string;
  cena: string | null;
  obcy: boolean;
  wlasciciel: string | null;
  pozaZakladem: boolean;
  metodaWyceny: string | null;
  cenaZakupu: string | null;
  kosztMaterialow: string | null;
}

export interface DaneSpisu {
  przyczyna: string | null;
  dataSpisu: string;
  wlasciciel: string | null;
  pozycje: DanePozycjiSpisu[];
  wskaznikKosztowUbocznychProc: string | null;
  pomniejszenieArt22p: string;
  pomniejszenieNieuregulowane: string;
  uwagi: string | null;
}

/** Metadane formularza spisu (ADR-044, ADR-062): nagłówek i powtarzalna pozycja, każde z układem; słowniki wg dnia `naDzien`. */
export interface MetadaneFormularzaSpisu {
  naDzien: string;
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
  polaPozycji: MetadanePola[];
  ukladPozycji: UkladZastosowany | null;
}

/** Metadane formularza roku podatkowego (`kpir.rok.zamkniecie`) albo wyniku dochodu rocznego (`kpir.rok.dochod`) z układem. */
export interface MetadaneRoku {
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
}

/** Przyczyna sporządzenia spisu (§ 20) ze słownika reguł, z etykietą przetłumaczoną przez serwer. */
export interface PrzyczynaSpisu {
  kod: string;
  etykieta: string;
  jednostka: string;
}

export interface ZrodloRemanentu {
  spisId: string | null;
  przyczyna: string | null;
  dataSpisu: string | null;
  wartosc: string;
}

export interface DochodRoczny {
  rok: number;
  wersjaWzoru: string;
  liczbaZapisow: number;
  przychod: string;
  remanentPoczatkowy: ZrodloRemanentu;
  zakupTowarow: string;
  kosztyUboczne: string;
  remanentKoncowy: ZrodloRemanentu;
  wydatki: string;
  wynagrodzeniaWNaturze: string;
  kosztyUzyskaniaPrzychodu: string;
  dochod: string;
  wskaznikKosztowUbocznychProc: string | null;
  brakSpisuPoczatkowego: boolean;
  brakSpisuKoncowego: boolean;
}

export interface ZamkniecieRoku {
  rok: number;
  okresy: { rok: number; miesiac: number; status: string }[];
  dochod: DochodRoczny;
}

/** Normalizuje wpis liczbowy użytkownika (przecinek dziesiętny) do decimal string; puste → null. */
export function liczbaJakoTekst(wartosc: string | null | undefined): string | null {
  const t = (wartosc ?? '').trim().replace(',', '.');
  return t === '' ? null : t;
}

export function czyPoprawnaLiczba(wartosc: string | null | undefined): boolean {
  const t = liczbaJakoTekst(wartosc);
  return t === null || /^-?\d+(\.\d+)?$/.test(t);
}

/** Klient API spisów z natury, dochodu rocznego i zamknięcia roku (`/api/v1/kpir/*`); kwoty jako decimal string (ADR-043). */
@Injectable({ providedIn: 'root' })
export class SpisyService {
  private readonly http = inject(HttpClient);

  lista(rok: number): Promise<SpisPodsumowanie[]> {
    return firstValueFrom(this.http.get<SpisPodsumowanie[]>(`${API}/spisy`, { params: { rok } }));
  }

  pobierz(id: string): Promise<Spis> {
    return firstValueFrom(this.http.get<Spis>(`${API}/spisy/${id}`));
  }

  /** Spis razem z akcjami dostępnymi wg stanu i uprawnień (`_actions`, ADR-047). */
  zAkcjami(id: string): Promise<OdpowiedzZAkcjami<Spis>> {
    return firstValueFrom(this.http.get<OdpowiedzZAkcjami<Spis>>(`${API}/spisy/${id}/akcje`));
  }

  metadaneFormularza(naDzien?: string | null): Promise<MetadaneFormularzaSpisu> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(
      this.http.get<MetadaneFormularzaSpisu>(`${API}/spisy/metadane-formularza`, { params }),
    );
  }

  przyczyny(naDzien?: string | null): Promise<PrzyczynaSpisu[]> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(this.http.get<PrzyczynaSpisu[]>(`${API}/spisy/przyczyny`, { params }));
  }

  metodyWyceny(naDzien?: string | null): Promise<MetodaWyceny[]> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(this.http.get<MetodaWyceny[]>(`${API}/spisy/metody-wyceny`, { params }));
  }

  utworz(dane: DaneSpisu | Record<string, unknown>): Promise<Spis> {
    return firstValueFrom(this.http.post<Spis>(`${API}/spisy`, dane));
  }

  zmien(id: string, dane: DaneSpisu | Record<string, unknown>): Promise<Spis> {
    return firstValueFrom(this.http.put<Spis>(`${API}/spisy/${id}`, dane));
  }

  usun(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/spisy/${id}`));
  }

  zatwierdz(id: string, dataZakonczenia: string, dataWyceny: string): Promise<Spis> {
    return firstValueFrom(
      this.http.post<Spis>(`${API}/spisy/${id}/zatwierdz`, { dataZakonczenia, dataWyceny }),
    );
  }

  otworz(id: string): Promise<Spis> {
    return firstValueFrom(this.http.post<Spis>(`${API}/spisy/${id}/otworz`, null));
  }

  wpiszDoKsiegi(id: string): Promise<{ id: string }> {
    return firstValueFrom(
      this.http.post<{ id: string }>(`${API}/spisy/${id}/wpisz-do-ksiegi`, null),
    );
  }

  metadaneZamknieciaRoku(): Promise<MetadaneRoku> {
    return firstValueFrom(this.http.get<MetadaneRoku>(`${API}/rok/metadane-zamkniecia`));
  }

  metadaneDochoduRocznego(): Promise<MetadaneRoku> {
    return firstValueFrom(this.http.get<MetadaneRoku>(`${API}/rok/metadane-dochodu`));
  }

  dochod(rok: number, wynagrodzeniaWNaturze?: string | null): Promise<DochodRoczny> {
    let params = new HttpParams().set('rok', rok);
    if (wynagrodzeniaWNaturze) {
      params = params.set('wynagrodzeniaWNaturze', wynagrodzeniaWNaturze);
    }
    return firstValueFrom(this.http.get<DochodRoczny>(`${API}/dochod`, { params }));
  }

  zamknijRok(
    rok: number,
    bezSpisu: boolean,
    wynagrodzeniaWNaturze: string | null,
  ): Promise<ZamkniecieRoku> {
    return firstValueFrom(
      this.http.post<ZamkniecieRoku>(`${API}/lata/${rok}/zamknij`, {
        bezSpisu,
        wynagrodzeniaWNaturze,
      }),
    );
  }
}
