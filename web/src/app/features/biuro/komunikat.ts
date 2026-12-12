import { problemZBledu } from '../../core/auth/problem';

/** Czytelny komunikat dla błędu API biura (403 → brak uprawnień, 404 → brak zasobu lub dostępu — serwer ich nie rozróżnia celowo). */
export function komunikatBledu(err: unknown): string {
  const p = problemZBledu(err);
  if (p.status === 403) {
    return p.detail ?? $localize`Brak uprawnień do tej operacji.`;
  }
  if (p.status === 404) {
    return $localize`Nie znaleziono zasobu albo brak do niego dostępu.`;
  }
  return p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`;
}
