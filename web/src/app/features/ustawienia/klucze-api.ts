import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { AdminService, KluczApi, Uprawnienie } from '../../core/admin/admin.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

@Component({
  selector: 'mkp-klucze-api',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Klucze API</h1></mat-card-header>
      <mat-card-content>
        @if (sekret(); as s) {
          <div role="status">
            <p i18n>
              Skopiuj klucz teraz — nie zostanie pokazany ponownie. Przechowuj go jak hasło.
            </p>
            <code>{{ s }}</code>
            <button mat-button type="button" (click)="kopiuj(s)" i18n>Kopiuj</button>
            <button mat-button type="button" (click)="sekret.set('')" i18n>Zamknij</button>
          </div>
        }
        <ul>
          @for (k of klucze(); track k.id) {
            <li>
              {{ k.nazwa }} ({{ k.prefiks }}…)
              @if (k.odwolany) {
                <em i18n>odwołany</em>
              } @else {
                <button mat-button type="button" (click)="odwolaj(k)" i18n>Odwołaj</button>
              }
            </li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Nowy klucz</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="utworz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa</mat-label>
            <input matInput formControlName="nazwa" required />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Ważność (dni)</mat-label>
            <input matInput type="number" formControlName="dni" required />
          </mat-form-field>
          <fieldset>
            <legend i18n>Uprawnienia</legend>
            @for (u of katalog(); track u.kod) {
              <mat-checkbox
                [checked]="wybrane().has(u.kod)"
                [disabled]="u.tylkoWlasciciel"
                (change)="przelacz(u.kod, $event.checked)"
                >{{ u.kod }}</mat-checkbox
              >
            }
          </fieldset>
          <button mat-flat-button type="submit" i18n>Utwórz klucz</button>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles:
    FORMULARZ_STYLE +
    ' :host { display: flex; flex-direction: column; gap: 16px; } fieldset { display: flex; flex-direction: column; border: 0; padding: 0; }',
})
export class KluczeApi implements OnInit {
  private readonly api = inject(AdminService);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly klucze = signal<KluczApi[]>([]);
  protected readonly katalog = signal<Uprawnienie[]>([]);
  protected readonly wybrane = signal<ReadonlySet<string>>(new Set());
  protected readonly sekret = signal('');
  protected readonly blad = signal('');
  protected readonly form = this.fb.group({
    nazwa: ['', Validators.required],
    dni: [90, [Validators.required, Validators.min(1), Validators.max(365)]],
  });

  async ngOnInit(): Promise<void> {
    this.katalog.set(await this.api.katalogUprawnien().catch(() => []));
    await this.odswiez();
  }

  protected przelacz(kod: string, zaznaczone: boolean): void {
    const s = new Set(this.wybrane());
    if (zaznaczone) {
      s.add(kod);
    } else {
      s.delete(kod);
    }
    this.wybrane.set(s);
  }

  protected kopiuj(tekst: string): Promise<void> {
    return navigator.clipboard.writeText(tekst).catch(() => undefined);
  }

  protected async odwolaj(k: KluczApi): Promise<void> {
    if (
      !(await this.potwierdzenie.zapytaj(
        $localize`Odwołać klucz „${k.nazwa}”? Tej operacji nie można cofnąć.`,
      ))
    ) {
      return;
    }
    await this.wykonaj(() => this.api.odwolajKlucz(k.id));
  }

  protected async utworz(): Promise<void> {
    if (this.form.invalid || this.wybrane().size === 0) {
      this.blad.set($localize`Podaj nazwę, ważność (1–365 dni) i co najmniej jedno uprawnienie.`);
      return;
    }
    const { nazwa, dni } = this.form.getRawValue();
    await this.wykonaj(async () => {
      const wynik = await this.api.utworzKlucz(nazwa.trim(), [...this.wybrane()], dni);
      this.sekret.set(wynik.sekret);
      this.form.reset({ nazwa: '', dni: 90 });
      this.wybrane.set(new Set());
    });
  }

  private async odswiez(): Promise<void> {
    this.klucze.set(await this.api.klucze());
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
