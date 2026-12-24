import { PozycjaMenu } from '../../core/auth/models';

export interface GrupaMenu {
  nazwa: string;
  pozycje: PozycjaMenu[];
  /** Odcień (oklch) — ten sam w panelu i na pulpicie, żeby moduł dało się poznać po kolorze. */
  odcien: number;
}

const ODCIENIE = [172, 255, 40, 310, 85, 215, 350, 140, 20, 280];

/** Pozycje menu z serwera pogrupowane w kolejności ich pierwszego wystąpienia. */
export function grupujMenu(menu: readonly PozycjaMenu[]): GrupaMenu[] {
  const grupy = new Map<string, PozycjaMenu[]>();
  for (const p of menu) {
    grupy.set(p.grupa, [...(grupy.get(p.grupa) ?? []), p]);
  }
  return [...grupy].map(([nazwa, pozycje], i) => ({
    nazwa,
    pozycje,
    odcien: ODCIENIE[i % ODCIENIE.length] ?? 172,
  }));
}

/** Grupa, do której prowadzi adres: wygrywa najdłuższa pasująca ścieżka (`/firma/wydruki` przed `/firma`). */
export function grupaAdresu(grupy: readonly GrupaMenu[], adres: string): string | null {
  const sciezka = adres.split(/[?#]/)[0] ?? '';
  const pasujace = grupy
    .flatMap((g) => g.pozycje.map((p) => ({ grupa: g.nazwa, sciezka: p.sciezka })))
    .filter((p) => sciezka === p.sciezka || sciezka.startsWith(`${p.sciezka}/`))
    .sort((a, b) => b.sciezka.length - a.sciezka.length);
  return pasujace[0]?.grupa ?? null;
}
