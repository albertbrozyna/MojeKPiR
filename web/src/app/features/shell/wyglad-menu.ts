import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { SessionService } from '../../core/auth/session.service';
import { PALETY, Paleta, Tryb, WygladService } from '../../core/wyglad/wyglad.service';
import { Ikona } from '../../shared/ui/ikona';

const TRYBY: { kod: Tryb; nazwa: string }[] = [
  { kod: 'systemowy', nazwa: $localize`Jak w systemie` },
  { kod: 'jasny', nazwa: $localize`Jasny` },
  { kod: 'ciemny', nazwa: $localize`Ciemny` },
];

/** Tryb jasny/ciemny i paleta kolorów. */
@Component({
  selector: 'mkp-wyglad-menu',
  imports: [MatButtonModule, MatMenuModule, Ikona],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      matIconButton
      type="button"
      [matMenuTriggerFor]="menu"
      aria-label="Wygląd"
      i18n-aria-label
    >
      <mkp-ikona nazwa="paleta" />
    </button>
    <span class="komunikat" role="status" [class.blad]="wynikFirmy() === false">
      @switch (wynikFirmy()) {
        @case (true) {
          <ng-container i18n>Zapisano paletę firmy.</ng-container>
        }
        @case (false) {
          <ng-container i18n>Nie udało się zapisać palety firmy.</ng-container>
        }
      }
    </span>
    <mat-menu #menu="matMenu" (opened)="wynikFirmy.set(null)">
      @for (t of tryby; track t.kod) {
        <button
          mat-menu-item
          role="menuitemradio"
          [attr.aria-checked]="wyglad.tryb() === t.kod"
          (click)="wyglad.ustaw({ tryb: t.kod })"
        >
          <span class="wiersz">
            {{ t.nazwa }}
            @if (wyglad.tryb() === t.kod) {
              <mkp-ikona nazwa="check" />
            }
          </span>
        </button>
      }
      <hr />
      @if (wyglad.paletaFirmy()) {
        <button
          mat-menu-item
          role="menuitemradio"
          [attr.aria-checked]="wyglad.jakWFirmie()"
          (click)="wyglad.ustaw({ paleta: null })"
        >
          <span class="wiersz">
            <ng-container i18n>Jak w firmie</ng-container>
            @if (wyglad.jakWFirmie()) {
              <mkp-ikona nazwa="check" />
            }
          </span>
        </button>
      }
      @for (p of palety; track p.kod) {
        <button
          mat-menu-item
          role="menuitemradio"
          [attr.aria-checked]="wybrana() === p.kod"
          (click)="wyglad.ustaw({ paleta: p.kod })"
        >
          <span class="wiersz">
            <span class="probka" [style.background]="p.kolor"></span>{{ p.nazwa }}
            @if (wybrana() === p.kod) {
              <mkp-ikona nazwa="check" />
            }
          </span>
        </button>
      }
      @if (wyglad.mozeZmienicFirme()) {
        <hr />
        @if (wyglad.paletaFirmy() !== wyglad.paleta()) {
          <button mat-menu-item (click)="ustawFirme(wyglad.paleta())" i18n>
            Ustaw tę paletę jako domyślną firmy
          </button>
        } @else {
          <button mat-menu-item (click)="ustawFirme(null)" i18n>Usuń domyślną paletę firmy</button>
        }
      }
    </mat-menu>
  `,
  styles: `
    .wiersz {
      display: flex;
      align-items: center;
      gap: 12px;
      min-width: 160px;
    }
    .wiersz mkp-ikona {
      margin-inline-start: auto;
    }
    .probka {
      width: 18px;
      height: 18px;
      border-radius: 50%;
    }
    :host {
      position: relative;
    }
    /* Udany zapis widać w menu, więc czyta go tylko czytnik ekranu; błąd widzi każdy. */
    .komunikat {
      position: absolute;
      inset-inline-end: 0;
      top: 100%;
      width: 1px;
      height: 1px;
      overflow: hidden;
      white-space: nowrap;
    }
    .komunikat.blad {
      z-index: 2;
      width: auto;
      height: auto;
      padding: 4px 8px;
      border-radius: 4px;
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }
    hr {
      border: 0;
      border-top: 1px solid var(--mkp-linia);
      margin: 4px 0;
    }
  `,
})
export class WygladMenu {
  protected readonly wyglad = inject(WygladService);
  protected readonly tryby = TRYBY;
  protected readonly palety = PALETY;
  protected readonly wybrana = computed(() =>
    this.wyglad.jakWFirmie() ? null : this.wyglad.paleta(),
  );

  /** Czy udał się ostatni zapis palety firmy; `null` = nie było zapisu. */
  protected readonly wynikFirmy = signal<boolean | null>(null);
  private readonly sesja = inject(SessionService);
  private readonly kto = computed(() => {
    const k = this.sesja.kontekst();
    return k ? `${k.userId}|${k.activeFirm?.id ?? ''}` : null;
  });

  constructor() {
    effect(() => {
      if (this.kto()) {
        void this.wyglad.wczytaj();
      }
    });
  }

  protected async ustawFirme(paleta: Paleta | null): Promise<void> {
    this.wynikFirmy.set(await this.wyglad.ustawFirme(paleta));
  }
}
