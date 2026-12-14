import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface Jezyk {
  kod: string;
  nazwa: string;
  domyslny: boolean;
  kluczy: number;
  doPrzetlumaczenia: number;
}

export interface UstawieniaJezyka {
  uzytkownik: string | null;
  firma: string | null;
  domyslny: string;
  biezacy: string;
  zrodlo: string;
}

interface Katalog {
  jezyk: string;
  wersja: string;
  komunikaty: Record<string, string>;
}

const BAZA = '/api/v1/tlumaczenia';

/**
 * Język interfejsu (ADR-064, etap 39b): lista języków i katalog z serwera, bieżący język
 * w sygnale (nagłówek `Accept-Language` dokłada interceptor), preferencja użytkownika zapisywana
 * na serwerze. Brak klucza w katalogu → zwracany jest sam klucz (żadnych twardych tekstów).
 */
@Injectable({ providedIn: 'root' })
export class JezykService {
  private readonly http = inject(HttpClient);

  readonly jezyki = signal<Jezyk[]>([]);
  readonly biezacy = signal<string | null>(null);
  private readonly komunikaty = signal<Record<string, string>>({});
  readonly wybrany = computed(() => this.jezyki().find((j) => j.kod === this.biezacy()) ?? null);

  /** Ładuje listę języków; dla zalogowanego bierze ustawienia z serwera, inaczej język przeglądarki. */
  async start(zalogowany: boolean): Promise<void> {
    this.jezyki.set(await firstValueFrom(this.http.get<Jezyk[]>(`${BAZA}/jezyki`)));
    let kod: string | null = null;
    if (zalogowany) {
      const u = await firstValueFrom(this.http.get<UstawieniaJezyka>(`${BAZA}/ustawienia`));
      kod = u.biezacy;
    }
    kod ??= this.zPrzegladarki();
    await this.ustaw(kod, false);
  }

  /** Przełącza język; `zapisz` utrwala wybór w ustawieniach użytkownika (tylko zalogowany). */
  async ustaw(kod: string | null, zapisz: boolean): Promise<void> {
    const znany = this.jezyki().find((j) => j.kod === kod) ?? this.jezyki().find((j) => j.domyslny);
    if (!znany) {
      return;
    }
    const katalog = await firstValueFrom(this.http.get<Katalog>(`${BAZA}/${znany.kod}`));
    this.komunikaty.set(katalog.komunikaty);
    this.biezacy.set(znany.kod);
    if (zapisz) {
      await firstValueFrom(this.http.put(`${BAZA}/ustawienia/uzytkownik`, { jezyk: znany.kod }));
    }
  }

  /** Tłumaczy klucz; `{nazwa}` w tekście zastępowane parametrami. */
  t(klucz: string, parametry?: Record<string, string | number>): string {
    let tekst = this.komunikaty()[klucz] ?? klucz;
    for (const [k, v] of Object.entries(parametry ?? {})) {
      tekst = tekst.replaceAll(`{${k}}`, String(v));
    }
    return tekst;
  }

  private zPrzegladarki(): string | null {
    const kod = (typeof navigator === 'undefined' ? '' : navigator.language).split('-')[0] ?? '';
    return this.jezyki().some((j) => j.kod === kod) ? kod : null;
  }
}
