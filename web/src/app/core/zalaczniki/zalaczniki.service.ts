import { HttpClient, HttpEventType, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, filter, firstValueFrom, map } from 'rxjs';
import { OdpowiedzZAkcjami, StronaKursorowa } from '../ui-engine/models';

export interface WersjaZalacznika {
  numer: number;
  nazwa: string;
  typTresci: string;
  rozmiar: number;
  sha256: string;
  statusSkanu: string;
  dodanoO: string;
  skanowanoO?: string | null;
  wKwarantannie?: boolean;
}

export interface Zalacznik {
  id: string;
  wlascicielTyp: string;
  wlascicielId: string;
  nazwa: string;
  aktualnaWersja: number;
  typTresci: string;
  rozmiar: number;
  sha256: string;
  statusSkanu: string;
  usuniety: boolean;
  retencjaDo: string | null;
  utworzonoO: string;
  wersje?: WersjaZalacznika[] | null;
  opis?: string | null;
  tagi?: string[] | null;
}

/** Karta pliku z serwera: metadane, opis właściciela i ograniczenia plików (`GET /zalaczniki/{id}/karta`). */
export interface KartaZalacznika {
  zalacznik: Zalacznik;
  wlascicielNazwa: string;
  wlascicielEtykieta: string | null;
  wlascicielSciezka: string | null;
  mozeZmieniac: boolean;
  retencjaTrwa: boolean;
  retencjaMinela: boolean;
  dozwoloneTypy: string[];
  maksRozmiarBajtow: number;
}

/** Postęp (0–100) albo wynik wysyłki. */
export type ZdarzenieWysylki =
  { rodzaj: 'postep'; procent: number } | { rodzaj: 'gotowe'; zalacznik: Zalacznik };

/**
 * Wskazówki po stronie klienta (UX): serwer jest jedynym źródłem prawdy (limit rozmiaru, sygnatura pliku, skan AV),
 * a wartości domyślne odpowiadają `Zalaczniki:MaksRozmiarBajtow` i `Zalaczniki:DozwoloneTypy`.
 */
export const WSKAZOWKI_ZALACZNIKOW = {
  maksRozmiarBajtow: 10 * 1024 * 1024,
  dozwoloneTypy: ['application/pdf', 'image/jpeg', 'image/png', 'text/plain'],
  rozszerzenia: '.pdf,.jpg,.jpeg,.png,.txt',
} as const;

/** Zwraca komunikat, jeśli plik na pewno zostanie odrzucony przez serwer; `null` = brak zastrzeżeń (decyduje serwer). */
export function sprawdzPlik(plik: Pick<File, 'size' | 'type' | 'name'>): string | null {
  if (plik.size === 0) {
    return $localize`Plik jest pusty.`;
  }
  if (plik.size > WSKAZOWKI_ZALACZNIKOW.maksRozmiarBajtow) {
    return $localize`Plik jest za duży (limit ${formatujRozmiar(WSKAZOWKI_ZALACZNIKOW.maksRozmiarBajtow)}).`;
  }
  const typ = plik.type;
  if (typ && !(WSKAZOWKI_ZALACZNIKOW.dozwoloneTypy as readonly string[]).includes(typ)) {
    return $localize`Niedozwolony typ pliku (${typ}). Dozwolone: PDF, JPEG, PNG, tekst.`;
  }
  return null;
}

export function formatujRozmiar(bajty: number): string {
  if (bajty < 1024) {
    return `${bajty} B`;
  }
  if (bajty < 1024 * 1024) {
    return `${(bajty / 1024).toFixed(1)} KiB`;
  }
  return `${(bajty / (1024 * 1024)).toFixed(1)} MiB`;
}

const API = '/api/v1/zalaczniki';

/** Załączniki (ADR-049); adresy list i uploadu pochodzą z `_actions` zasobu-właściciela, reszta z kontraktu `/api/v1/zalaczniki`. */
@Injectable({ providedIn: 'root' })
export class ZalacznikiService {
  private readonly http = inject(HttpClient);

  /** `url` to `href` akcji „Załączniki” (zawiera właściciela). */
  lista = (url: string, usuniete: boolean) =>
    firstValueFrom(
      this.http.get<StronaKursorowa<Zalacznik>>(
        usuniete ? `${url}${url.includes('?') ? '&' : '?'}usuniete=true` : url,
      ),
    );

  szczegoly = (id: string) => firstValueFrom(this.http.get<Zalacznik>(`${API}/${id}`));

  karta = (id: string) =>
    firstValueFrom(this.http.get<OdpowiedzZAkcjami<KartaZalacznika>>(`${API}/${id}/karta`));

  adresTresci = (id: string, wersja: number) => `${API}/${id}/wersje/${wersja}/tresc`;

  /** Pełna zamiana tagów i opisu (brak opisu go czyści). */
  ustawTagi = (id: string, tagi: string[], opis: string | null) =>
    firstValueFrom(this.http.put<Zalacznik>(`${API}/${id}/tagi`, { tagi, opis }));

  skanuj = (id: string, wersja: number) =>
    firstValueFrom(
      this.http.post<Zalacznik>(
        `${API}/${id}/skanuj`,
        {},
        { params: new HttpParams().set('wersja', wersja) },
      ),
    );

  /** Pola tekstowe muszą poprzedzać plik (serwer czyta strumieniowo). */
  wyslij(url: string, wlascicielTyp: string, wlascicielId: string, plik: File) {
    const f = new FormData();
    f.append('wlascicielTyp', wlascicielTyp);
    f.append('wlascicielId', wlascicielId);
    f.append('plik', plik, plik.name);
    return this.multipart(url, f);
  }

  nowaWersja(id: string, plik: File) {
    const f = new FormData();
    f.append('plik', plik, plik.name);
    return this.multipart(`${API}/${id}/wersje`, f);
  }

  pobierz = (id: string, wersja?: number) =>
    firstValueFrom(
      this.http.get(`${API}/${id}/tresc`, {
        params: wersja ? new HttpParams().set('wersja', wersja) : undefined,
        responseType: 'blob',
      }),
    );

  usun = (id: string) => firstValueFrom(this.http.delete(`${API}/${id}`));

  przywroc = (id: string) => firstValueFrom(this.http.post(`${API}/${id}/przywroc`, {}));

  ustawRetencje = (id: string, retencjaDo: string | null) =>
    firstValueFrom(this.http.put(`${API}/${id}/retencja`, { retencjaDo }));

  private multipart(url: string, body: FormData): Observable<ZdarzenieWysylki> {
    return this.http.post<Zalacznik>(url, body, { observe: 'events', reportProgress: true }).pipe(
      map((e): ZdarzenieWysylki | null => {
        if (e.type === HttpEventType.UploadProgress) {
          return {
            rodzaj: 'postep',
            procent: e.total ? Math.min(100, Math.round((100 * e.loaded) / e.total)) : 0,
          };
        }
        if (e.type === HttpEventType.Response && e.body) {
          return { rodzaj: 'gotowe', zalacznik: e.body };
        }
        return null;
      }),
      filter((e): e is ZdarzenieWysylki => e !== null),
    );
  }
}
