import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { AdminService, Czlonek, Rola, Zaproszenie } from '../../core/admin/admin.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

@Component({
  selector: 'mkp-czlonkowie',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Członkowie</h1></mat-card-header>
      <mat-card-content>
        <ul>
          @for (c of czlonkowie(); track c.userId) {
            <li>
              {{ c.email ?? c.userId }} — {{ c.status }}
              @if (c.status === 'zawieszone') {
                <button mat-button type="button" (click)="przywroc(c)" i18n>Przywróć</button>
              } @else {
                <button mat-button type="button" (click)="zawies(c)" i18n>Zawieś</button>
              }
              <button mat-button type="button" (click)="usun(c)" i18n>Usuń</button>
            </li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Zaproszenia</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="zapros()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>E-mail</mat-label>
            <input matInput type="email" formControlName="email" required />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Rola</mat-label>
            <mat-select formControlName="rolaId" required>
              @for (r of role(); track r.id) {
                <mat-option [value]="r.id">{{ r.nazwa }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Zaproś</button>
        </form>
        <ul>
          @for (z of zaproszenia(); track z.id) {
            <li>
              {{ z.email }} — {{ z.status }}
              @if (z.status === 'oczekujace') {
                <button mat-button type="button" (click)="cofnij(z)" i18n>Cofnij</button>
              }
            </li>
          }
        </ul>
      </mat-card-content>
    </mat-card>
  `,
  styles: FORMULARZ_STYLE + ' :host { display: flex; flex-direction: column; gap: 16px; }',
})
export class Czlonkowie implements OnInit {
  private readonly api = inject(AdminService);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly czlonkowie = signal<Czlonek[]>([]);
  protected readonly zaproszenia = signal<Zaproszenie[]>([]);
  protected readonly role = signal<Rola[]>([]);
  protected readonly blad = signal('');
  protected readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    rolaId: ['', Validators.required],
  });

  ngOnInit(): Promise<void> {
    return this.odswiez();
  }

  protected zawies = (c: Czlonek) => this.wykonaj(() => this.api.zawies(c.userId));
  protected przywroc = (c: Czlonek) => this.wykonaj(() => this.api.przywroc(c.userId));
  protected async usun(c: Czlonek): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Usunąć członka z firmy?`))) {
      return;
    }
    await this.wykonaj(() => this.api.usunCzlonka(c.userId));
  }
  protected cofnij = (z: Zaproszenie) => this.wykonaj(() => this.api.cofnijZaproszenie(z.id));

  protected async zapros(): Promise<void> {
    if (this.form.invalid) {
      this.blad.set($localize`Podaj e-mail i wybierz rolę.`);
      return;
    }
    const { email, rolaId } = this.form.getRawValue();
    await this.wykonaj(async () => {
      await this.api.zapros(email, rolaId);
      this.form.reset();
    });
  }

  private async odswiez(): Promise<void> {
    this.czlonkowie.set(await this.api.czlonkowie());
    this.zaproszenia.set(await this.api.zaproszenia().catch(() => []));
    this.role.set(await this.api.role().catch(() => []));
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
      await this.odswiez();
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (p.detail ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}
