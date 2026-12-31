import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface RaportZgodnosci {
  id: string;
  od: string;
  do: string;
  sekcje: string[];
  status: string;
  blad: string | null;
  kompletny: boolean;
  nazwaPliku: string | null;
  rozmiar: number | null;
  sha256: string | null;
  manifestSha256: string | null;
  hashGlowyAudytu: string | null;
  lancuchAudytuPoprawny: boolean | null;
  liczbaPlikow: number | null;
  utworzonoO: string;
  zakonczonoO: string | null;
  wygasaO: string | null;
}

export interface SekcjaRaportu {
  kod: string;
  nazwa: string;
  wymaganeUprawnienie: string | null;
  dostepna: boolean;
}

export interface ProblemWeryfikacji {
  kod: string;
  szczegol: string | null;
}

export interface WynikWeryfikacji {
  poprawny: boolean;
  podpisPoprawny: boolean;
  sprawdzonoPlikow: number;
  raportId: string | null;
  problemy: ProblemWeryfikacji[];
}

export const URL_RAPORT_ZGODNOSCI = '/api/v1/raport-zgodnosci';

/** Raport zgodności dla kontroli (etap 25, ADR-108): zlecenie, lista, weryfikacja. Pobranie pliku idzie przez `PlikiZSerwera`. */
@Injectable({ providedIn: 'root' })
export class RaportZgodnosciService {
  private readonly http = inject(HttpClient);

  sekcje = () => firstValueFrom(this.http.get<SekcjaRaportu[]>(`${URL_RAPORT_ZGODNOSCI}/sekcje`));

  lista = (limit = 20) =>
    firstValueFrom(this.http.get<RaportZgodnosci[]>(`${URL_RAPORT_ZGODNOSCI}?limit=${limit}`));

  zlec = (od: string, doDnia: string, sekcje: string[] | null, kluczIdempotencji: string) =>
    firstValueFrom(
      this.http.post<RaportZgodnosci>(
        URL_RAPORT_ZGODNOSCI,
        { od, do: doDnia, sekcje },
        { headers: { 'Idempotency-Key': kluczIdempotencji } },
      ),
    );

  weryfikuj = (id: string) =>
    firstValueFrom(this.http.get<WynikWeryfikacji>(`${URL_RAPORT_ZGODNOSCI}/${id}/weryfikacja`));

  weryfikujPlik(plik: File) {
    const f = new FormData();
    f.append('plik', plik, plik.name);
    return firstValueFrom(
      this.http.post<WynikWeryfikacji>(`${URL_RAPORT_ZGODNOSCI}/weryfikacja`, f),
    );
  }
}

/** Etykieta stanu zlecenia (kody z serwera: Oczekuje, WToku, Gotowy, Blad, Wygasl). */
export function etykietaStatusuRaportu(status: string): string {
  switch (status) {
    case 'Oczekuje':
      return $localize`Oczekuje w kolejce`;
    case 'WToku':
      return $localize`Trwa generowanie`;
    case 'Gotowy':
      return $localize`Gotowy`;
    case 'Blad':
      return $localize`Błąd`;
    case 'Wygasl':
      return $localize`Wygasł`;
    default:
      return status;
  }
}

/** Czy zlecenie jeszcze się liczy (ekran odświeża listę, dopóki jakiekolwiek jest w toku). */
export function wToku(r: Pick<RaportZgodnosci, 'status'>): boolean {
  return r.status === 'Oczekuje' || r.status === 'WToku';
}
