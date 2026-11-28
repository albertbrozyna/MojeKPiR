import { HttpClient, HttpHeaders } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { PotwierdzenieDialog } from './potwierdzenie-dialog';

/**
 * Pasek akcji zasobu: renderuje `_actions` z serwera (bez twardych reguł „kiedy pokazać przycisk”).
 * Wyłączona akcja pokazuje powód; POST/PUT dostają `Idempotency-Key`, usuwanie wymaga potwierdzenia.
 */
@Component({
  selector: 'mkp-action-bar',
  imports: [MatButtonModule, MatDialogModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @for (a of akcje(); track a.id) {
      <button
        mat-stroked-button
        type="button"
        [disabled]="!a.enabled || trwa()"
        [attr.aria-describedby]="a.enabled ? null : 'powod-' + a.id"
        (click)="wykonaj(a)"
      >
        {{ a.label }}
      </button>
      @if (!a.enabled && a.disabledReason) {
        <span class="powod" [id]="'powod-' + a.id">{{ a.disabledReason }}</span>
      }
    }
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
  `,
})
export class ActionBar {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);

  readonly akcje = input.required<AkcjaZasobu[]>();
  readonly wykonano = output<AkcjaZasobu>();
  readonly blad = output<BladZSerwera>();
  protected readonly trwa = signal(false);

  protected async wykonaj(akcja: AkcjaZasobu): Promise<void> {
    if (akcja.method === 'DELETE') {
      const ok = await firstValueFrom(
        this.dialog
          .open<PotwierdzenieDialog, string, boolean>(PotwierdzenieDialog, { data: akcja.label })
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
