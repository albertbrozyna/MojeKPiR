import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  InjectionToken,
  OnInit,
  inject,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Ikona } from '../../shared/ui/ikona';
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
  imports: [RouterLink, Ikona],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a
      class="dzwonek"
      routerLink="/powiadomienia"
      [attr.aria-label]="etykieta()"
      data-testid="dzwonek"
    >
      <mkp-ikona nazwa="bell" />
      @if (api.nieprzeczytane() > 0) {
        <span class="licznik" data-testid="licznik">{{ api.nieprzeczytane() }}</span>
      }
    </a>
  `,
  styles:
    ':host { display: inline-flex; align-items: center; } .dzwonek.dzwonek { position: relative; display: inline-flex; color: var(--mat-sys-on-surface-variant); padding: 10px; } .licznik { position: absolute; top: 2px; right: 0; box-sizing: border-box; min-width: 16px; height: 16px; padding: 0 4px; border-radius: 8px; background: var(--mat-sys-error); color: var(--mat-sys-on-error); font: 600 11px/16px var(--mat-sys-body-small-font); text-align: center; }',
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
