import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  InjectionToken,
  OnInit,
  inject,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { PowiadomieniaService } from '../../core/powiadomienia/powiadomienia.service';

/** Odstęp odświeżania licznika w ms; 0 wyłącza odpytywanie (testy). */
export const POWIADOMIENIA_ODSWIEZANIE_MS = new InjectionToken<number>(
  'POWIADOMIENIA_ODSWIEZANIE_MS',
  {
    providedIn: 'root',
    factory: () => 60_000,
  },
);

/**
 * Dzwonek w nagłówku powłoki: licznik nieprzeczytanych powiadomień z odświeżaniem co minutę. Błąd odpytywania
 * (np. brak uprawnień) nie przerywa pracy aplikacji — licznik zostaje bez zmian.
 */
@Component({
  selector: 'mkp-dzwonek',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a
      class="dzwonek"
      routerLink="/powiadomienia"
      [attr.aria-label]="etykieta()"
      data-testid="dzwonek"
    >
      <svg viewBox="0 0 24 24" width="24" height="24" aria-hidden="true" focusable="false">
        <path
          fill="currentColor"
          d="M12 22a2 2 0 0 0 2-2h-4a2 2 0 0 0 2 2zm6-6V11c0-3.1-1.6-5.6-4.5-6.3V4a1.5 1.5 0 0 0-3 0v.7C7.6 5.4 6 7.9 6 11v5l-2 2v1h16v-1l-2-2z"
        />
      </svg>
      @if (api.nieprzeczytane() > 0) {
        <span class="licznik" data-testid="licznik">{{ api.nieprzeczytane() }}</span>
      }
    </a>
  `,
  styles:
    ':host { display: inline-flex; align-items: center; } .dzwonek { position: relative; display: inline-flex; color: inherit; padding: 8px; } .licznik { position: absolute; top: 2px; right: 0; min-width: 18px; padding: 0 4px; border-radius: 9px; background: var(--mat-sys-error); color: var(--mat-sys-on-error); font-size: 0.75em; text-align: center; }',
})
export class Dzwonek implements OnInit {
  protected readonly api = inject(PowiadomieniaService);
  private readonly odstep = inject(POWIADOMIENIA_ODSWIEZANIE_MS);
  private readonly destroyRef = inject(DestroyRef);

  protected etykieta(): string {
    return $localize`Powiadomienia: ${this.api.nieprzeczytane()} nieprzeczytanych`;
  }

  async ngOnInit(): Promise<void> {
    await this.odswiez();
    if (this.odstep > 0) {
      const timer = setInterval(() => void this.odswiez(), this.odstep);
      this.destroyRef.onDestroy(() => clearInterval(timer));
    }
  }

  private async odswiez(): Promise<void> {
    try {
      await this.api.odswiezLicznik();
    } catch {
      // Licznik jest pomocniczy: błąd sieci lub 403 nie może zakłócać pracy.
    }
  }
}
