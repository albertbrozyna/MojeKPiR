import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Biuro, BiuroService } from '../../core/biuro/biuro.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { komunikatBledu } from './komunikat';

/** Strona główna biura: moje biura i założenie nowego (wymaga konta z MFA — serwer wymusza). */
@Component({
  selector: 'mkp-biuro-start',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Biuro rachunkowe</h1></mat-card-header>
      <mat-card-content>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <ul data-testid="biura">
          @for (b of biura(); track b.id) {
            <li>
              <a [routerLink]="['/biuro', b.id]">{{ b.nazwa }}</a> ({{ b.rola }})
              <a mat-button [routerLink]="['/biuro', b.id, 'zespol']" i18n>Zespół i grupy</a>
              <a mat-button [routerLink]="['/biuro', b.id, 'powiazania']" i18n>Klienci i dostęp</a>
            </li>
          } @empty {
            <li i18n>Nie należysz do żadnego biura.</li>
          }
        </ul>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Załóż biuro</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="utworz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa biura</mat-label>
            <input matInput formControlName="nazwa" maxlength="200" required />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="form.invalid" i18n>Załóż</button>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles: [':host { display: block; }', FORMULARZ_STYLE],
})
export class BiuroStart implements OnInit {
  private readonly api = inject(BiuroService);
  private readonly fb = inject(FormBuilder);

  protected readonly biura = signal<Biuro[]>([]);
  protected readonly blad = signal('');
  protected readonly form = this.fb.nonNullable.group({
    nazwa: ['', [Validators.required, Validators.maxLength(200)]],
  });

  async ngOnInit(): Promise<void> {
    await this.odswiez();
  }

  protected async utworz(): Promise<void> {
    if (this.form.invalid) {
      return;
    }
    this.blad.set('');
    try {
      await this.api.utworz(this.form.controls.nazwa.value.trim());
      this.form.reset();
      await this.odswiez();
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }

  private async odswiez(): Promise<void> {
    try {
      this.biura.set(await this.api.biura());
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }
}
