import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { problemZBledu } from '../../core/auth/problem';
import {
  KanalPowiadomien,
  PowiadomieniaService,
  TrybPoczty,
} from '../../core/powiadomienia/powiadomienia.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';

/** Preferencje powiadomień użytkownika: kanały (skrzynka jest zawsze włączona), tryb e-mail i wyciszone typy. */
@Component({
  selector: 'mkp-preferencje-powiadomien',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Preferencje powiadomień</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
          <fieldset>
            <legend i18n>Kanały</legend>
            @for (k of kanaly(); track k.kod) {
              <mat-checkbox
                [checked]="wybrane().includes(k.kod)"
                [disabled]="k.obowiazkowy"
                (change)="przelaczKanal(k.kod, $event.checked)"
                [attr.data-kanal]="k.kod"
                >{{ k.nazwa }}</mat-checkbox
              >
            }
          </fieldset>
          <mat-form-field appearance="outline">
            <mat-label i18n>Wiadomości e-mail</mat-label>
            <mat-select formControlName="tryb">
              <mat-option value="Natychmiast" i18n>Każde powiadomienie osobno</mat-option>
              <mat-option value="Zestawienie" i18n>Jedno dzienne zestawienie</mat-option>
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Wyciszone typy (oddzielone spacją)</mat-label>
            <input matInput formControlName="wyciszone" />
          </mat-form-field>
          <button mat-flat-button type="submit" i18n>Zapisz</button>
        </form>
        @if (komunikat()) {
          <p role="status" data-testid="komunikat">{{ komunikat() }}</p>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles:
    FORMULARZ_STYLE + ' fieldset { display: flex; flex-direction: column; border: 0; padding: 0; }',
})
export class PreferencjePowiadomienStrona implements OnInit {
  private readonly api = inject(PowiadomieniaService);

  protected readonly kanaly = signal<KanalPowiadomien[]>([]);
  protected readonly wybrane = signal<string[]>([]);
  protected readonly komunikat = signal('');
  protected readonly blad = signal('');

  protected readonly form = new FormGroup({
    tryb: new FormControl<TrybPoczty>('Natychmiast', { nonNullable: true }),
    wyciszone: new FormControl('', { nonNullable: true }),
  });

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const [kanaly, p] = await Promise.all([this.api.kanaly(), this.api.preferencje()]);
      this.kanaly.set(kanaly);
      this.wybrane.set(p.kanaly);
      this.form.patchValue({ tryb: p.tryb, wyciszone: p.wyciszoneTypy.join(' ') });
    });
  }

  protected przelaczKanal(kod: string, wlaczony: boolean): void {
    this.wybrane.update((w) => (wlaczony ? [...new Set([...w, kod])] : w.filter((k) => k !== kod)));
  }

  protected async zapisz(): Promise<void> {
    const v = this.form.getRawValue();
    await this.wykonaj(async () => {
      const zapisane = await this.api.ustawPreferencje({
        kanaly: this.wybrane(),
        tryb: v.tryb,
        wyciszoneTypy: v.wyciszone.split(/\s+/).filter((t) => t.length > 0),
      });
      this.wybrane.set(zapisane.kanaly);
      this.komunikat.set($localize`Zapisano preferencje.`);
    });
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    this.komunikat.set('');
    try {
      await akcja();
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}
