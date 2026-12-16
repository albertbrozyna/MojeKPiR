import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadanePola, OdpowiedzZAkcjami, StronaKursorowa } from '../ui-engine/models';
import { UkladZastosowany } from '../uklady/uklad-model';

const API = '/api/v1/kpir';

export type StatusWpisu = 'Roboczy' | 'Zaksiegowany';
export type StatusOkresu = 'Otwarty' | 'Zamkniety' | 'Zablokowany';

export interface WpisKpir {
  id: string;
  status: StatusWpisu;
  rodzaj: string;
  wersjaWzoru: string;
  dataZdarzenia: string;
  rok: number;
  miesiac: number;
  lp: number | null;
  lpMiesiac: number | null;
  zbiorczy: boolean;
  teksty: Record<string, string>;
  kodKrajuIdentyfikatora: string | null;
  kwoty: Record<string, string>;
  podstawaDowoduWewnetrznego: string | null;
  daneDowoduWewnetrznego: Record<string, string>;
  powiazanyWpisId: string | null;
  uzasadnienie: string | null;
  wersjaTresci: number;
  utworzonoO: string;
  zaksiegowanoO: string | null;
}

export interface WersjaTresciWpisu {
  wersja: number;
  teksty: Record<string, string>;
  kodKrajuIdentyfikatora: string | null;
  podstawaDowoduWewnetrznego: string | null;
  daneDowoduWewnetrznego: Record<string, string>;
  uzasadnienie: string;
  zastapionoO: string;
  zastapilUzytkownikId: string | null;
}

export interface OkresKpir {
  rok: number;
  miesiac: number;
  status: StatusOkresu;
  robocze: number;
  zaksiegowane: number;
  zmienionoO: string | null;
  uzasadnienie: string | null;
}

export interface SumaKolumny {
  kolumna: number;
  kod: string;
  etykieta: string;
  sumowanie: string;
  miesiac: string;
  narastajaco: string;
}

export interface PodsumowanieKpir {
  rok: number;
  miesiac: number;
  wersjaWzoru: string;
  liczbaZapisow: number;
  kolumny: SumaKolumny[];
}

export interface PoleWzoru {
  kolumna: number;
  kod: string;
  etykieta: string;
  rodzaj: string;
  grupa: string;
  grupaEtykieta: string;
}

export interface WzorKpir {
  wersja: string;
  pola: PoleWzoru[];
}

export interface ZaksiegowanyWpis {
  id: string;
  lp: number;
  lpMiesiac: number;
}

export interface MetadaneFormularzaKpir {
  wersjaWzoru: string;
  naDzien: string;
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface TrescWpisu {
  teksty?: Record<string, string | null> | null;
  kodKrajuIdentyfikatora?: string | null;
  podstawaDowoduWewnetrznego?: string | null;
  daneDowoduWewnetrznego?: Record<string, string | null> | null;
}

/** Klient API księgi KPiR (`/api/v1/kpir/*`); kwoty zawsze jako tekst (decimal string, ADR-043). */
@Injectable({ providedIn: 'root' })
export class KpirService {
  private readonly http = inject(HttpClient);

  /** Adres metadanych formularza; `naDzien` wybiera wzór obowiązujący w dniu zdarzenia. */
  adresMetadanychFormularza(): string {
    return `${API}/metadane-formularza`;
  }

  metadaneFormularza(naDzien?: string | null): Promise<MetadaneFormularzaKpir> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(
      this.http.get<MetadaneFormularzaKpir>(this.adresMetadanychFormularza(), { params }),
    );
  }

  wzor(naDzien?: string | null): Promise<WzorKpir> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(this.http.get<WzorKpir>(`${API}/wzor`, { params }));
  }

  pobierz(id: string): Promise<OdpowiedzZAkcjami<WpisKpir>> {
    return firstValueFrom(this.http.get<OdpowiedzZAkcjami<WpisKpir>>(`${API}/wpisy/${id}`));
  }

  /** Wszystkie zapisy roboczy (bufor) miesiąca — kolejne strony aż do wyczerpania kursora. */
  async bufor(rok: number, miesiac: number): Promise<WpisKpir[]> {
    const wynik: WpisKpir[] = [];
    let kursor: string | null = null;
    do {
      let params = new HttpParams()
        .set('rok', rok)
        .set('miesiac', miesiac)
        .set('status', 'Roboczy')
        .set('limit', 100);
      if (kursor) {
        params = params.set('cursor', kursor);
      }
      const strona: StronaKursorowa<WpisKpir> = await firstValueFrom(
        this.http.get<StronaKursorowa<WpisKpir>>(`${API}/wpisy`, { params }),
      );
      wynik.push(...strona.items);
      kursor = strona.nextCursor;
    } while (kursor);
    return wynik;
  }

  utworz(dane: Record<string, unknown>): Promise<WpisKpir> {
    return firstValueFrom(
      this.http.post<WpisKpir>(`${API}/wpisy`, dane, {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  zmien(id: string, dane: Record<string, unknown>): Promise<WpisKpir> {
    return firstValueFrom(this.http.put<WpisKpir>(`${API}/wpisy/${id}`, dane));
  }

  usun(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/wpisy/${id}`));
  }

  /** Księguje wskazane zapisy albo wszystkie zapisy bufora okresu `RRRR-MM` (nie oba naraz). */
  zaksieguj(cel: { ids: string[] } | { okres: string }): Promise<ZaksiegowanyWpis[]> {
    return firstValueFrom(this.http.post<ZaksiegowanyWpis[]>(`${API}/wpisy/zaksieguj`, cel));
  }

  korygujTresc(id: string, tresc: TrescWpisu, uzasadnienie: string): Promise<WpisKpir> {
    return firstValueFrom(
      this.http.post<WpisKpir>(`${API}/wpisy/${id}/korekta-tresci`, { tresc, uzasadnienie }),
    );
  }

  storno(id: string, data: string, uzasadnienie: string | null): Promise<WpisKpir> {
    return firstValueFrom(
      this.http.post<WpisKpir>(`${API}/wpisy/${id}/storno`, { data, uzasadnienie }),
    );
  }

  wersje(id: string): Promise<WersjaTresciWpisu[]> {
    return firstValueFrom(this.http.get<WersjaTresciWpisu[]>(`${API}/wpisy/${id}/wersje`));
  }

  okresy(rok: number): Promise<OkresKpir[]> {
    return firstValueFrom(this.http.get<OkresKpir[]>(`${API}/okresy`, { params: { rok } }));
  }

  zamknijOkres(rok: number, miesiac: number): Promise<OkresKpir> {
    return firstValueFrom(
      this.http.post<OkresKpir>(`${API}/okresy/${rok}/${miesiac}/zamknij`, null),
    );
  }

  zablokujOkres(rok: number, miesiac: number): Promise<OkresKpir> {
    return firstValueFrom(
      this.http.post<OkresKpir>(`${API}/okresy/${rok}/${miesiac}/zablokuj`, null),
    );
  }

  /** Odblokowanie wymaga uwierzytelnienia step-up (obsługuje je globalny interceptor) i uzasadnienia. */
  odblokujOkres(rok: number, miesiac: number, uzasadnienie: string): Promise<OkresKpir> {
    return firstValueFrom(
      this.http.post<OkresKpir>(`${API}/okresy/${rok}/${miesiac}/odblokuj`, { uzasadnienie }),
    );
  }

  podsumowanie(okres: string): Promise<PodsumowanieKpir> {
    return firstValueFrom(
      this.http.get<PodsumowanieKpir>(`${API}/podsumowanie`, { params: { okres } }),
    );
  }
}
