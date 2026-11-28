import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';

@Component({
  selector: 'mkp-potwierdzenie-dialog',
  imports: [MatDialogModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title i18n>Potwierdź operację</h2>
    <mat-dialog-content>{{ etykieta }}?</mat-dialog-content>
    <mat-dialog-actions>
      <button mat-button [mat-dialog-close]="false" i18n>Anuluj</button>
      <button mat-flat-button [mat-dialog-close]="true" i18n>Potwierdź</button>
    </mat-dialog-actions>
  `,
})
export class PotwierdzenieDialog {
  protected readonly etykieta = inject<string>(MAT_DIALOG_DATA);
}
