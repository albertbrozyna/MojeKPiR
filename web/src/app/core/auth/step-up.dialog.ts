import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { SessionService } from './session.service';
import { problemZBledu } from './problem';

@Component({
  selector: 'mkp-step-up-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title i18n>Potwierdź tożsamość</h2>
    <form [formGroup]="form" (ngSubmit)="potwierdz()">
      <mat-dialog-content>
        <p i18n>
          Ta operacja wymaga ponownego potwierdzenia. Podaj kod z aplikacji uwierzytelniającej albo
          hasło.
        </p>
        <mat-form-field appearance="outline">
          <mat-label i18n>Kod uwierzytelniający</mat-label>
          <input matInput formControlName="kod" autocomplete="one-time-code" inputmode="numeric" />
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label i18n>Hasło</mat-label>
          <input matInput type="password" formControlName="haslo" autocomplete="current-password" />
        </mat-form-field>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" (click)="ref.close(false)" i18n>Anuluj</button>
        <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Potwierdź</button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    mat-form-field {
      width: 100%;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class StepUpDialog {
  protected readonly ref = inject(MatDialogRef<StepUpDialog, boolean>);
  private readonly sesja = inject(SessionService);
  protected readonly form = inject(FormBuilder).nonNullable.group({ kod: '', haslo: '' });
  protected readonly blad = signal('');
  protected readonly trwa = signal(false);

  protected async potwierdz(): Promise<void> {
    const { kod, haslo } = this.form.getRawValue();
    if (!kod && !haslo) {
      this.blad.set($localize`Podaj kod lub hasło.`);
      return;
    }
    this.trwa.set(true);
    try {
      await this.sesja.stepUp(kod || null, haslo || null);
      this.ref.close(true);
    } catch (err) {
      this.blad.set(problemZBledu(err).detail ?? $localize`Nie udało się potwierdzić tożsamości.`);
    } finally {
      this.trwa.set(false);
    }
  }
}
