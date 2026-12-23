import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { nazwaZNaglowka } from '../kpir/jpk.service';

/** Pobieranie plików z API; błąd w treści binarnej wraca jako zwykły `ProblemDetails`, żeby ekran mógł go pokazać. */
@Injectable({ providedIn: 'root' })
export class PlikiZSerwera {
  private readonly http = inject(HttpClient);

  /** Z `dane` — POST (np. podgląd niezapisanych ustawień), bez — GET. */
  async pobierz(url: string, nazwaDomyslna: string, dane?: unknown): Promise<void> {
    try {
      const odp = await firstValueFrom(
        this.http.request(dane === undefined ? 'GET' : 'POST', url, {
          body: dane,
          observe: 'response',
          responseType: 'blob',
        }),
      );
      this.zapisz(
        odp.body as Blob,
        nazwaZNaglowka(odp.headers.get('Content-Disposition'), nazwaDomyslna),
      );
    } catch (e) {
      throw await odczytajBlad(e);
    }
  }

  zapisz(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = nazwa;
    a.click();
    URL.revokeObjectURL(url);
  }
}

async function odczytajBlad(e: unknown): Promise<unknown> {
  if (!(e instanceof HttpErrorResponse) || !(e.error instanceof Blob)) {
    return e;
  }
  try {
    return new HttpErrorResponse({
      error: JSON.parse(await e.error.text()),
      headers: e.headers,
      status: e.status,
      statusText: e.statusText,
      url: e.url ?? undefined,
    });
  } catch {
    return e;
  }
}
