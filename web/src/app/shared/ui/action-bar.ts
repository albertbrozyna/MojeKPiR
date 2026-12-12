import { HttpClient, HttpHeaders } from '@angular/common/http';
import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { PotwierdzenieDialog } from './potwierdzenie-dialog';

/** Dozwolone style z serwera → klasa CSS (nieznany styl = domyślny; wartość z serwera nigdy nie trafia do klasy wprost). */
const STYLE: Readonly<Record<string, string>> = {
  primary: 'styl-primary',
  secondary: 'styl-secondary',
  success: 'styl-success',
  warning: 'styl-warning',
  danger: 'styl-danger',
};

const IKONA = /^[a-z0-9_]{1,48}$/;

export function klasaStylu(style: string | null | undefined): string {
  return (style && STYLE[style]) || '';
}

/** Nazwa ikony tylko z bezpiecznego zbioru znaków (inaczej brak ikony). */
export function bezpiecznaIkona(icon: string | null | undefined): string | null {
  return icon && IKONA.test(icon) ? icon : null;
}

/** Czy zdarzenie klawiatury odpowiada skrótowi z serwera (np. `Ctrl+Shift+K`); porównanie po `code`, więc niezależne od układu. */
export function pasujeSkrot(
  skrot: string,
  e: Pick<KeyboardEvent, 'code' | 'ctrlKey' | 'altKey' | 'shiftKey' | 'metaKey'>,
): boolean {
  const czesci = skrot.split('+');
  const klawisz = czesci.at(-1) ?? '';
  const mod = new Set(czesci.slice(0, -1));
  const kod = /^\d$/.test(klawisz) ? `Digit${klawisz}` : `Key${klawisz}`;
  return (
    e.code === kod &&
    e.ctrlKey === mod.has('Ctrl') &&
    e.altKey === mod.has('Alt') &&
    e.shiftKey === mod.has('Shift') &&
    !e.metaKey
  );
}

/** Wartość `aria-keyshortcuts` (`Ctrl` → `Control`). */
export function ariaSkrot(skrot: string): string {
  return skrot.replace('Ctrl', 'Control');
}

type Pozycja =
  | { readonly rodzaj: 'akcja'; readonly akcja: AkcjaZasobu }
  | { readonly rodzaj: 'grupa'; readonly nazwa: string; readonly akcje: AkcjaZasobu[] };

/**
 * Pasek akcji zasobu: renderuje `_actions` z serwera (bez twardych reguł „kiedy pokazać przycisk”).
 * Honoruje dostosowania serwera (ADR-047): kolejność (tablica jest już uporządkowana), etykieta, ikona, styl, skrót,
 * tekst potwierdzenia i grupa (akcje z tą samą grupą trafiają do jednego menu w miejscu pierwszej z nich).
 * Wyłączona akcja pokazuje powód; POST/PUT dostają `Idempotency-Key`, usuwanie i akcje z `confirm` wymagają potwierdzenia.
 */
@Component({
  selector: 'mkp-action-bar',
  imports: [MatButtonModule, MatDialogModule, MatIconModule, MatMenuModule, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown)': 'naKlawisz($event)' },
  template: `
    @for (p of pozycje(); track $index) {
      @if (p.rodzaj === 'akcja') {
        <ng-container
          [ngTemplateOutlet]="przycisk"
          [ngTemplateOutletContext]="{ $implicit: p.akcja }"
        />
      } @else {
        <button mat-stroked-button type="button" [matMenuTriggerFor]="menu" [disabled]="trwa()">
          {{ p.nazwa }}
        </button>
        <mat-menu #menu="matMenu">
          @for (a of p.akcje; track a.id) {
            <button
              mat-menu-item
              type="button"
              [disabled]="!a.enabled || trwa()"
              [attr.title]="a.enabled ? null : a.disabledReason"
              [attr.aria-keyshortcuts]="a.shortcut ? aria(a.shortcut) : null"
              (click)="wykonaj(a)"
            >
              @if (ikona(a); as i) {
                <mat-icon aria-hidden="true">{{ i }}</mat-icon>
              }
              <span>{{ a.label }}</span>
            </button>
          }
        </mat-menu>
      }
    }
    <ng-template #przycisk let-a>
      <button
        mat-stroked-button
        type="button"
        [class]="klasa(a.style)"
        [disabled]="!a.enabled || trwa()"
        [attr.aria-describedby]="a.enabled ? null : 'powod-' + a.id"
        [attr.aria-keyshortcuts]="a.shortcut ? aria(a.shortcut) : null"
        [attr.title]="a.shortcut"
        (click)="wykonaj(a)"
      >
        @if (ikona(a); as i) {
          <mat-icon aria-hidden="true">{{ i }}</mat-icon>
        }
        {{ a.label }}
      </button>
      @if (!a.enabled && a.disabledReason) {
        <span class="powod" [id]="'powod-' + a.id">{{ a.disabledReason }}</span>
      }
    </ng-template>
  `,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .powod {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }
    .styl-primary {
      --mat-button-outlined-label-text-color: var(--mat-sys-on-primary);
      background: var(--mat-sys-primary);
    }
    .styl-secondary {
      --mat-button-outlined-label-text-color: var(--mat-sys-on-secondary-container);
      background: var(--mat-sys-secondary-container);
    }
    .styl-danger {
      --mat-button-outlined-label-text-color: var(--mat-sys-error);
      --mat-button-outlined-outline-color: var(--mat-sys-error);
    }
    .styl-warning {
      --mat-button-outlined-label-text-color: var(--mat-sys-tertiary);
      --mat-button-outlined-outline-color: var(--mat-sys-tertiary);
    }
    .styl-success {
      --mat-button-outlined-label-text-color: var(--mat-sys-primary);
      --mat-button-outlined-outline-color: var(--mat-sys-primary);
    }
  `,
})
export class ActionBar {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);

  readonly akcje = input.required<AkcjaZasobu[]>();
  readonly wykonano = output<AkcjaZasobu>();
  readonly blad = output<BladZSerwera>();
  protected readonly trwa = signal(false);

  protected readonly klasa = klasaStylu;
  protected readonly aria = ariaSkrot;
  protected readonly ikona = (a: AkcjaZasobu) => bezpiecznaIkona(a.icon);

  /** Kolejność jak z serwera; grupa zajmuje miejsce pierwszej swojej akcji. */
  protected readonly pozycje = computed<Pozycja[]>(() => {
    const wynik: Pozycja[] = [];
    const grupy = new Map<string, AkcjaZasobu[]>();
    for (const a of this.akcje()) {
      const nazwa = a.group?.trim();
      if (!nazwa) {
        wynik.push({ rodzaj: 'akcja', akcja: a });
        continue;
      }
      const istniejaca = grupy.get(nazwa);
      if (istniejaca) {
        istniejaca.push(a);
      } else {
        const lista = [a];
        grupy.set(nazwa, lista);
        wynik.push({ rodzaj: 'grupa', nazwa, akcje: lista });
      }
    }
    return wynik;
  });

  protected naKlawisz(e: KeyboardEvent): void {
    if (e.defaultPrevented || e.repeat || czyPoleEdycji(e.target)) {
      return;
    }
    const akcja = this.akcje().find((a) => a.shortcut && a.enabled && pasujeSkrot(a.shortcut, e));
    if (akcja && !this.trwa()) {
      e.preventDefault();
      void this.wykonaj(akcja);
    }
  }

  protected async wykonaj(akcja: AkcjaZasobu): Promise<void> {
    if (akcja.confirm || akcja.method === 'DELETE') {
      const ok = await firstValueFrom(
        this.dialog
          .open<PotwierdzenieDialog, string | { komunikat: string }, boolean>(PotwierdzenieDialog, {
            data: akcja.confirm ? { komunikat: akcja.confirm } : akcja.label,
          })
          .afterClosed(),
      );
      if (!ok) {
        return;
      }
    }
    this.trwa.set(true);
    try {
      const naglowki = ['POST', 'PUT'].includes(akcja.method)
        ? new HttpHeaders({ 'Idempotency-Key': crypto.randomUUID() })
        : undefined;
      await firstValueFrom(
        this.http.request(akcja.method, akcja.href, {
          headers: naglowki,
          body: akcja.method === 'GET' ? undefined : {},
        }),
      );
      this.wykonano.emit(akcja);
    } catch (err) {
      this.blad.emit(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}

function czyPoleEdycji(cel: EventTarget | null): boolean {
  return (
    cel instanceof HTMLElement &&
    (['INPUT', 'TEXTAREA', 'SELECT'].includes(cel.tagName) || cel.isContentEditable)
  );
}
