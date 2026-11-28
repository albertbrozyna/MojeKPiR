import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { AdminService, Rola, Uprawnienie } from '../../core/admin/admin.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

@Component({
  selector: 'mkp-role',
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
      <mat-card-header><h1 mat-card-title i18n>Role i uprawnienia</h1></mat-card-header>
      <mat-card-content>
        <ul>
          @for (r of role(); track r.id) {
            <li>
              <strong>{{ r.nazwa }}</strong> ({{ r.liczbaCzlonkow }})
              @if (r.systemowa) {
                <em i18n>systemowa</em>
              } @else {
                <button mat-button type="button" (click)="usun(r)" i18n>Usuń</button>
              }
              <button mat-button type="button" (click)="edytuj(r)" [disabled]="r.systemowa" i18n>
                Uprawnienia
              </button>
            </li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header>
        <h2 mat-card-title>
          @if (edytowana(); as e) {
            <ng-container i18n>Uprawnienia roli</ng-container> {{ e.nazwa }}
          } @else {
            <ng-container i18n>Nowa rola</ng-container>
          }
        </h2>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
          @if (!edytowana()) {
            <mat-form-field appearance="outline">
              <mat-label i18n>Nazwa</mat-label>
              <input matInput formControlName="nazwa" required />
            </mat-form-field>
          }
          <fieldset>
            <legend i18n>Uprawnienia</legend>
            @for (u of katalog(); track u.kod) {
              <mat-checkbox
                [checked]="wybrane().has(u.kod)"
                [disabled]="u.tylkoWlasciciel"
                (change)="przelacz(u.kod, $event.checked)"
                >{{ u.kod }} — {{ u.opis }}</mat-checkbox
              >
            }
          </fieldset>
          <button mat-flat-button type="submit" i18n>Zapisz</button>
          @if (edytowana()) {
            <button mat-button type="button" (click)="anuluj()" i18n>Anuluj</button>
          }
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles:
    FORMULARZ_STYLE +
    ' :host { display: flex; flex-direction: column; gap: 16px; } fieldset { display: flex; flex-direction: column; border: 0; padding: 0; }',
})
export class RoleStrona implements OnInit {
  private readonly api = inject(AdminService);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly role = signal<Rola[]>([]);
  protected readonly katalog = signal<Uprawnienie[]>([]);
  protected readonly wybrane = signal<ReadonlySet<string>>(new Set());
  protected readonly edytowana = signal<Rola | null>(null);
  protected readonly blad = signal('');
  protected readonly form = this.fb.group({ nazwa: ['', Validators.required] });

  async ngOnInit(): Promise<void> {
    this.katalog.set(await this.api.katalogUprawnien());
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

  protected edytuj(r: Rola): void {
    this.edytowana.set(r);
    this.wybrane.set(new Set(r.uprawnienia));
  }

  protected anuluj(): void {
    this.edytowana.set(null);
    this.wybrane.set(new Set());
  }

  protected usun = (r: Rola) => this.wykonaj(() => this.api.usunRole(r.id));

  protected async zapisz(): Promise<void> {
    const e = this.edytowana();
    if (!e && this.form.invalid) {
      this.blad.set($localize`Podaj nazwę roli.`);
      return;
    }
    await this.wykonaj(async () => {
      const kody = [...this.wybrane()];
      if (e) {
        await this.api.ustawUprawnieniaRoli(e.id, kody);
      } else {
        await this.api.utworzRole(this.form.getRawValue().nazwa.trim(), null, kody);
      }
      this.form.reset();
      this.anuluj();
    });
  }

  private async odswiez(): Promise<void> {
    this.role.set(await this.api.role());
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
