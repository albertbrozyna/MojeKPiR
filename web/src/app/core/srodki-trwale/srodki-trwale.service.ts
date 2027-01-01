import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadanePola, OdpowiedzZAkcjami } from '../ui-engine/models';
import { UkladZastosowany } from '../uklady/uklad-model';

const API = '/api/v1/srodki-trwale';

export interface PozycjaPlanu {
  rok: number;
  miesiac: number;
  kwota: string;
  umorzenie: string;
  wartoscNetto: string;
  rokKsiegowania: number;
  miesiacKsiegowania: number;
  zaksiegowano: boolean;
}

export interface OdpisAmortyzacyjny {
  rok: number;
  miesiac: number;
  kwota: string;
  /** Część odpisu będąca kosztem podatkowym (samochód ponad limit wartości). */
  kosztPodatkowy?: string | null;
  wpisKpirId: string | null;
}

export interface ZmianaWartosci {
  lp: number;
  data: string;
  kwota: string;
  opis: string;
}

export interface SrodekTrwaly {
  id: string;
  rodzaj: string;
  numerInwentarzowy: string;
  nazwa: string;
  symbolKst: string | null;
  nazwaKst: string | null;
  dataNabycia: string;
  dataPrzyjecia: string;
  dataWprowadzenia: string;
  wartoscPoczatkowa: string;
  dowodNabycia: string | null;
  metoda: string;
  metodaEtykieta: string;
  algorytm: string;
  wariant: string | null;
  stawkaWykazuProc: string;
  wspolczynnik: string;
  stawkaProc: string;
  okresOdpisow: string;
  pierwszyOdpis: string;
  oswiadczenia: string[];
  uwagi: string | null;
  status: string;
  dataZbycia: string | null;
  opisZbycia: string | null;
  sposobNabycia?: string | null;
  /** Odpisy sprzed przejścia na program (ADR-114): ostatni ich miesiąc i suma. */
  otwarcieDo?: string | null;
  otwarcieUmorzenie?: string | null;
  przyczynaWykreslenia?: string | null;
  numerKsefZbycia?: string | null;
  kosztZbycia?: string | null;
  wpisKpirZbyciaId?: string | null;
  wartosc: string;
  umorzenie: string;
  wartoscNetto: string;
  zmiany: ZmianaWartosci[];
  odpisy: OdpisAmortyzacyjny[];
  plan: PozycjaPlanu[];
  polaWlasne?: Record<string, unknown> | null;
}

export interface WariantMetody {
  kod: string;
  etykieta: string;
  jednostka: string;
  minMiesiecy: number | null;
  stalaStawkaProc: string | null;
}

export interface Oswiadczenie {
  kod: string;
  etykieta: string;
}

export interface MetodaAmortyzacji {
  kod: string;
  etykieta: string;
  jednostka: string;
  algorytm: string;
  rodzaje: string[];
  stawkaZWykazu: boolean;
  maksWspolczynnik: string;
  warianty: WariantMetody[];
  wymaganeOswiadczenia: Oswiadczenie[];
  minWartosc: string | null;
  maksWartosc: string | null;
}

export interface OdpisNaliczony {
  id: string;
  numerInwentarzowy: string;
  nazwa: string;
  kwota: string;
  kosztPodatkowy?: string | null;
}

export interface OdpisPominiety {
  id: string;
  numerInwentarzowy: string;
  nazwa: string;
  kod: string;
  komunikat: string;
}

export interface NaliczenieAmortyzacji {
  rok: number;
  miesiac: number;
  suma: string;
  wpisKpirId: string | null;
  odpisy: OdpisNaliczony[];
  pominiete: OdpisPominiety[];
  /** Odpisy ujęte, ale wymagające sprawdzenia (np. samochód bez karty pojazdu). */
  ostrzezenia?: OdpisPominiety[] | null;
}

export interface AutomatAmortyzacji {
  wlaczony: boolean;
  zmienionoO: string | null;
}

export interface PlanRokuPozycja {
  id: string;
  numerInwentarzowy: string;
  nazwa: string;
  miesiace: string[];
  suma: string;
}

export interface PlanAmortyzacjiRoku {
  rok: number;
  pozycje: PlanRokuPozycja[];
  razem: string[];
  suma: string;
}

/** Metadane karty i formularzy akcji (zwiększenie, zbycie, naliczenie), każdy z układem (ADR-044). */
export interface MetadaneSrodkowTrwalych {
  naDzien: string;
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
  polaZwiekszenia: MetadanePola[];
  ukladZwiekszenia: UkladZastosowany | null;
  polaZbycia: MetadanePola[];
  ukladZbycia: UkladZastosowany | null;
  polaNaliczenia: MetadanePola[];
  ukladNaliczenia: UkladZastosowany | null;
  /** Dane opisowe do JPK_ST, zmieniane także po pierwszym odpisie. */
  polaDanychEwidencji: MetadanePola[];
  ukladDanychEwidencji: UkladZastosowany | null;
}

/** Klient API ewidencji środków trwałych i WNiP (`/api/v1/srodki-trwale`); kwoty jako decimal string (ADR-043). */
@Injectable({ providedIn: 'root' })
export class SrodkiTrwaleService {
  private readonly http = inject(HttpClient);

  /** Karta razem z akcjami dostępnymi wg stanu i uprawnień (`_actions`, ADR-047). */
  zAkcjami(id: string): Promise<OdpowiedzZAkcjami<SrodekTrwaly>> {
    return firstValueFrom(this.http.get<OdpowiedzZAkcjami<SrodekTrwaly>>(`${API}/${id}`));
  }

  metadane(naDzien?: string | null): Promise<MetadaneSrodkowTrwalych> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(this.http.get<MetadaneSrodkowTrwalych>(`${API}/metadane`, { params }));
  }

  metody(naDzien?: string | null): Promise<MetodaAmortyzacji[]> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(this.http.get<MetodaAmortyzacji[]>(`${API}/metody`, { params }));
  }

  przyjmij(dane: Record<string, unknown>, kluczIdempotencji: string): Promise<SrodekTrwaly> {
    return firstValueFrom(
      this.http.post<SrodekTrwaly>(API, dane, {
        headers: { 'Idempotency-Key': kluczIdempotencji },
      }),
    );
  }

  zmien(id: string, dane: Record<string, unknown>): Promise<SrodekTrwaly> {
    return firstValueFrom(this.http.put<SrodekTrwaly>(`${API}/${id}`, dane));
  }

  usun(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/${id}`));
  }

  zwiekszWartosc(id: string, dane: Record<string, unknown>): Promise<SrodekTrwaly> {
    return firstValueFrom(this.http.post<SrodekTrwaly>(`${API}/${id}/zwieksz-wartosc`, dane));
  }

  /** Likwidacja albo sprzedaż (art. 22n ust. 3 pkt 10) — kończy amortyzację z miesiącem zbycia. */
  zbyj(id: string, sprzedaz: boolean, dane: Record<string, unknown>): Promise<SrodekTrwaly> {
    const akcja = sprzedaz ? 'sprzedaz' : 'likwidacja';
    return firstValueFrom(this.http.post<SrodekTrwaly>(`${API}/${id}/${akcja}`, dane));
  }

  /** Wywołuj po zgodzie użytkownika na warunki z treści pytania akcji. */
  kosztZbycia(id: string): Promise<SrodekTrwaly> {
    return firstValueFrom(
      this.http.post<SrodekTrwaly>(`${API}/${id}/koszt-zbycia`, { potwierdzamWarunki: true }),
    );
  }

  daneEwidencji(id: string, dane: Record<string, unknown>): Promise<SrodekTrwaly> {
    return firstValueFrom(this.http.put<SrodekTrwaly>(`${API}/${id}/dane-ewidencji`, dane));
  }

  naliczOdpisy(
    rok: number,
    miesiac: number,
    kluczIdempotencji: string,
  ): Promise<NaliczenieAmortyzacji> {
    return firstValueFrom(
      this.http.post<NaliczenieAmortyzacji>(
        `${API}/odpisy`,
        { rok, miesiac },
        { headers: { 'Idempotency-Key': kluczIdempotencji } },
      ),
    );
  }

  /** Comiesięczne naliczanie odpisów bez udziału człowieka (ustawienie firmy). */
  automat(): Promise<AutomatAmortyzacji> {
    return firstValueFrom(this.http.get<AutomatAmortyzacji>(`${API}/automat`));
  }

  ustawAutomat(wlaczony: boolean): Promise<AutomatAmortyzacji> {
    return firstValueFrom(this.http.put<AutomatAmortyzacji>(`${API}/automat`, { wlaczony }));
  }

  planRoku(rok: number): Promise<PlanAmortyzacjiRoku> {
    return firstValueFrom(
      this.http.get<PlanAmortyzacjiRoku>(`${API}/plan-amortyzacji`, { params: { rok } }),
    );
  }
}
