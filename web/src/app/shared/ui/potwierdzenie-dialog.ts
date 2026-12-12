import { ChangeDetectionStrategy, Component, Injectable, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';

@Component({
  selector: 'mkp-potwierdzenie-dialog',
  imports: [MatDialogModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title i18n>Potwierdź operację</h2>
    <mat-dialog-content>{{ komunikat }}</mat-dialog-content>
    <mat-dialog-actions>
      <button mat-button [mat-dialog-close]="false" i18n>Anuluj</button>
      <button mat-flat-button [mat-dialog-close]="true" i18n>Potwierdź</button>
    </mat-dialog-actions>
  `,
})
export class PotwierdzenieDialog {
  private readonly dane = inject<string | { komunikat: string }>(MAT_DIALOG_DATA);

  /** Tekst z serwera (`confirm` akcji) albo domyślne „{etykieta}?”. */
  protected readonly komunikat =
    typeof this.dane === 'string' ? `${this.dane}?` : this.dane.komunikat;
}

/** Jedno miejsce na potwierdzenie operacji destrukcyjnych (usunięcie, odwołanie) — spójny dialog w całej aplikacji. */
@Injectable({ providedIn: 'root' })
export class Potwierdzenie {
  private readonly dialog = inject(MatDialog);

  zapytaj(komunikat: string): Promise<boolean> {
    return firstValueFrom(
      this.dialog.open(PotwierdzenieDialog, { data: { komunikat } }).afterClosed(),
    ).then((v) => v === true);
  }
}
