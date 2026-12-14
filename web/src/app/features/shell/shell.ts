import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { MatToolbarModule } from '@angular/material/toolbar';
import { SessionService } from '../../core/auth/session.service';
import { PozycjaMenu } from '../../core/auth/models';
import { Dzwonek } from '../powiadomienia/dzwonek';
import { PrzelacznikJezyka } from './przelacznik-jezyka';

@Component({
  selector: 'mkp-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatButtonModule,
    MatMenuModule,
    MatToolbarModule,
    Dzwonek,
    PrzelacznikJezyka,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="skip-link" href="#tresc" (click)="przejdzDoTresci($event)" i18n>Przejdź do treści</a>
    <mat-toolbar color="primary" role="banner">
      <span class="marka" i18n>MojeKPiR</span>
      <span class="spacer"></span>
      <mkp-przelacznik-jezyka />
      @if (sesja.kontekst(); as ctx) {
        @if (maPowiadomienia()) {
          <mkp-dzwonek />
        }
        @if (ctx.firms.length > 0) {
          <button mat-button [matMenuTriggerFor]="firmy">
            <ng-container i18n>Firma:</ng-container> {{ ctx.activeFirm?.nazwa ?? 'wybierz' }}
          </button>
          <mat-menu #firmy="matMenu">
            @for (f of ctx.firms; track f.id) {
              <button mat-menu-item (click)="przelacz(f.id)">{{ f.nazwa }}</button>
            }
          </mat-menu>
        }
        <button mat-button (click)="wyloguj()" i18n>Wyloguj ({{ ctx.email }})</button>
      }
    </mat-toolbar>
    @if (sesja.zalogowany()) {
      <nav aria-label="Menu główne" i18n-aria-label>
        @for (g of grupy(); track g.nazwa) {
          <h2>{{ g.nazwa }}</h2>
          <ul>
            @for (p of g.pozycje; track p.kod) {
              <li>
                <a
                  [routerLink]="p.sciezka"
                  routerLinkActive="aktywna"
                  ariaCurrentWhenActive="page"
                  >{{ p.etykieta }}</a
                >
              </li>
            }
          </ul>
        }
      </nav>
    }
    <main id="tresc" tabindex="-1">
      <router-outlet />
    </main>
  `,
  styleUrl: './shell.scss',
})
export class Shell {
  /** `<base href="/">` zamieniłby `#tresc` w nawigację do `/#tresc` — przenosimy fokus ręcznie. */
  protected przejdzDoTresci(zdarzenie: Event): void {
    zdarzenie.preventDefault();
    document.getElementById('tresc')?.focus();
  }

  protected readonly sesja = inject(SessionService);
  private readonly router = inject(Router);

  protected readonly maPowiadomienia = computed(() =>
    this.sesja.menu().some((p) => p.kod === 'powiadomienia'),
  );

  protected readonly grupy = computed(() => {
    const mapa = new Map<string, PozycjaMenu[]>();
    for (const p of this.sesja.menu()) {
      mapa.set(p.grupa, [...(mapa.get(p.grupa) ?? []), p]);
    }
    return [...mapa].map(([nazwa, pozycje]) => ({ nazwa, pozycje }));
  });

  protected async przelacz(id: string): Promise<void> {
    await this.sesja.przelaczFirme(id);
    await this.router.navigateByUrl('/');
  }

  protected async wyloguj(): Promise<void> {
    await this.sesja.wyloguj();
    await this.router.navigateByUrl('/logowanie');
  }
}
