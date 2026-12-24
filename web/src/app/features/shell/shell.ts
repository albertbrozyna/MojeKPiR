import { A11yModule } from '@angular/cdk/a11y';
import { BreakpointObserver } from '@angular/cdk/layout';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { MatToolbarModule } from '@angular/material/toolbar';
import { filter, map } from 'rxjs';
import { SessionService } from '../../core/auth/session.service';
import { Ikona } from '../../shared/ui/ikona';
import { Dzwonek } from '../powiadomienia/dzwonek';
import { grupujMenu } from './grupy-menu';
import { MenuBoczne } from './menu-boczne';
import { PrzelacznikJezyka } from './przelacznik-jezyka';
import { WygladMenu } from './wyglad-menu';

/** Powłoka: panel boczny z menu z serwera (na wąskim ekranie wysuwany), pasek z firmą i kontem, treść. */
@Component({
  selector: 'mkp-shell',
  imports: [
    A11yModule,
    RouterOutlet,
    RouterLink,
    MatButtonModule,
    MatMenuModule,
    MatToolbarModule,
    Dzwonek,
    Ikona,
    MenuBoczne,
    PrzelacznikJezyka,
    WygladMenu,
  ],
  host: { '(document:keydown.escape)': 'zamknij()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="skip-link" href="#tresc" (click)="przejdzDoTresci($event)" i18n>Przejdź do treści</a>
    @if (sesja.zalogowany()) {
      @if (wysuniety()) {
        <button
          type="button"
          class="zaslona"
          tabindex="-1"
          (click)="zamknij()"
          aria-label="Zamknij menu"
          i18n-aria-label
        ></button>
      }
      <aside
        id="panel"
        [class.otwarty]="otwarty()"
        [inert]="waski() && !otwarty()"
        [cdkTrapFocus]="wysuniety()"
        [cdkTrapFocusAutoCapture]="wysuniety()"
      >
        <a class="marka" routerLink="/"
          ><span class="znak" aria-hidden="true"></span
          ><ng-container i18n>MojeKPiR</ng-container></a
        >
        <mkp-menu-boczne [grupy]="grupy()" />
      </aside>
    }
    <div class="obszar" [class.bez-panelu]="!sesja.zalogowany()" [inert]="wysuniety()">
      <mat-toolbar role="banner">
        @if (sesja.zalogowany()) {
          <button
            matIconButton
            type="button"
            class="menu"
            #przyciskMenu
            aria-controls="panel"
            [attr.aria-expanded]="otwarty()"
            (click)="otwarty.set(true)"
            aria-label="Menu"
            i18n-aria-label
          >
            <mkp-ikona nazwa="menu" />
          </button>
        } @else {
          <span class="marka"
            ><span class="znak" aria-hidden="true"></span
            ><ng-container i18n>MojeKPiR</ng-container></span
          >
        }
        @if (sesja.kontekst(); as ctx) {
          @if (ctx.firms.length > 0) {
            <button mat-button class="firma" [matMenuTriggerFor]="firmy">
              <span class="skrot"
                ><ng-container i18n>Firma:</ng-container>
                {{ ctx.activeFirm?.nazwa ?? 'wybierz' }}</span
              >
              <mkp-ikona matButtonIcon iconPositionEnd nazwa="strzalka" />
            </button>
            <mat-menu #firmy="matMenu">
              @for (f of ctx.firms; track f.id) {
                <button mat-menu-item (click)="przelacz(f.id)">{{ f.nazwa }}</button>
              }
            </mat-menu>
          }
        }
        <span class="spacer"></span>
        <mkp-wyglad-menu />
        <mkp-przelacznik-jezyka />
        @if (sesja.kontekst(); as ctx) {
          @if (maPowiadomienia()) {
            <mkp-dzwonek />
          }
          <button
            matIconButton
            type="button"
            [matMenuTriggerFor]="konto"
            aria-label="Konto użytkownika"
            i18n-aria-label
          >
            <mkp-ikona nazwa="konto" />
          </button>
          <mat-menu #konto="matMenu">
            <p class="email">{{ ctx.email }}</p>
            <a mat-menu-item routerLink="/konto" i18n>Ustawienia konta</a>
            <button mat-menu-item (click)="wyloguj()" i18n>Wyloguj</button>
          </mat-menu>
        }
      </mat-toolbar>
      <main id="tresc" tabindex="-1">
        <router-outlet />
      </main>
    </div>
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

  /** Panel wysuwany na wąskim ekranie; próg jak w `shell.scss`. */
  protected readonly waski = toSignal(
    inject(BreakpointObserver)
      .observe('(max-width: 1023px)')
      .pipe(map((s) => s.matches)),
    { initialValue: false },
  );
  protected readonly otwarty = signal(false);
  protected readonly wysuniety = computed(
    () => this.waski() && this.otwarty() && this.sesja.zalogowany(),
  );

  private readonly przyciskMenu = viewChild('przyciskMenu', { read: ElementRef });
  private readonly injector = inject(Injector);

  /** Zamyka wysunięty panel i oddaje fokus przyciskowi (dopiero po renderze przestaje być `inert`). */
  protected zamknij(): void {
    if (!this.wysuniety()) {
      return;
    }
    this.otwarty.set(false);
    afterNextRender(
      () => (this.przyciskMenu()?.nativeElement as HTMLElement | undefined)?.focus(),
      { injector: this.injector },
    );
  }

  protected readonly maPowiadomienia = computed(() =>
    this.sesja.menu().some((p) => p.kod === 'powiadomienia'),
  );

  protected readonly grupy = computed(() => grupujMenu(this.sesja.menu()));

  constructor() {
    this.router.events
      .pipe(
        filter((z) => z instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.otwarty.set(false));
  }

  protected async przelacz(id: string): Promise<void> {
    await this.sesja.przelaczFirme(id);
    await this.router.navigateByUrl('/');
  }

  protected async wyloguj(): Promise<void> {
    await this.sesja.wyloguj();
    await this.router.navigateByUrl('/logowanie');
  }
}
