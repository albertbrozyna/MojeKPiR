import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import {
  BiuroService,
  CzlonekBiura,
  GrupaBiura,
  RolaBiura,
  ZaproszenieBiura,
} from '../../core/biuro/biuro.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { komunikatBledu } from './komunikat';

/** Członkowie biura, zaproszenia operatorów (e-mail) i grupy; role biura: wlasciciel / operator / asystent. */
@Component({
  selector: 'mkp-biuro-zespol',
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
      <mat-card-header><h1 mat-card-title i18n>Zespół biura</h1></mat-card-header>
      <mat-card-content>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <ul data-testid="czlonkowie">
          @for (c of czlonkowie(); track c.userId) {
            <li>
              {{ c.email ?? c.userId }} — {{ c.rola }} ({{ c.status }})
              <button mat-button type="button" (click)="usunCzlonka(c)" i18n>Usuń</button>
            </li>
          }
        </ul>
        <h2 i18n>Zaproszenia</h2>
        <ul data-testid="zaproszenia">
          @for (z of zaproszenia(); track z.id) {
            <li>
              {{ z.email }} — {{ z.rola }} ({{ z.status }})
              <button mat-button type="button" (click)="anuluj(z)" i18n>Anuluj</button>
            </li>
          }
        </ul>
        <form [formGroup]="zaproszenie" (ngSubmit)="zapros()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>E-mail</mat-label>
            <input matInput type="email" formControlName="email" required />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Rola w biurze</mat-label>
            <mat-select formControlName="rola">
              @for (r of role; track r) {
                <mat-option [value]="r">{{ r }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="zaproszenie.invalid" i18n>
            Zaproś
          </button>
        </form>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Grupy</h2></mat-card-header>
      <mat-card-content>
        <ul data-testid="grupy">
          @for (g of grupy(); track g.id) {
            <li>
              {{ g.nazwa }} ({{ g.czlonkowie.length }})
              <button mat-button type="button" (click)="usunGrupe(g)" i18n>Usuń</button>
            </li>
          }
        </ul>
        <form [formGroup]="grupa" (ngSubmit)="dodajGrupe()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa grupy</mat-label>
            <input matInput formControlName="nazwa" maxlength="100" required />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="grupa.invalid" i18n>Dodaj grupę</button>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles: [':host { display: block; }', FORMULARZ_STYLE],
})
export class BiuroZespol implements OnInit {
  private readonly api = inject(BiuroService);
  private readonly fb = inject(FormBuilder);
  private readonly biuroId = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  protected readonly role: RolaBiura[] = ['Operator', 'Asystent', 'Wlasciciel'];
  protected readonly czlonkowie = signal<CzlonekBiura[]>([]);
  protected readonly zaproszenia = signal<ZaproszenieBiura[]>([]);
  protected readonly grupy = signal<GrupaBiura[]>([]);
  protected readonly blad = signal('');

  protected readonly zaproszenie = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    rola: ['Operator' as RolaBiura],
  });
  protected readonly grupa = this.fb.nonNullable.group({
    nazwa: ['', [Validators.required, Validators.maxLength(100)]],
  });

  async ngOnInit(): Promise<void> {
    await this.odswiez();
  }

  protected zapros = () =>
    this.wykonaj(async () => {
      const { email, rola } = this.zaproszenie.getRawValue();
      await this.api.zaprosCzlonka(this.biuroId, email.trim(), rola, []);
      this.zaproszenie.reset({ email: '', rola: 'Operator' });
    });

  protected anuluj = (z: ZaproszenieBiura) =>
    this.wykonaj(() => this.api.anulujZaproszenie(this.biuroId, z.id));

  protected usunCzlonka = (c: CzlonekBiura) =>
    this.wykonaj(() => this.api.usunCzlonka(this.biuroId, c.userId));

  protected dodajGrupe = () =>
    this.wykonaj(async () => {
      await this.api.utworzGrupe(this.biuroId, this.grupa.controls.nazwa.value.trim(), null);
      this.grupa.reset();
    });

  protected usunGrupe = (g: GrupaBiura) =>
    this.wykonaj(() => this.api.usunGrupe(this.biuroId, g.id));

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
      await this.odswiez();
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }

  private async odswiez(): Promise<void> {
    try {
      const [c, z, g] = await Promise.all([
        this.api.czlonkowie(this.biuroId),
        this.api.zaproszenia(this.biuroId),
        this.api.grupy(this.biuroId),
      ]);
      this.czlonkowie.set(c);
      this.zaproszenia.set(z);
      this.grupy.set(g);
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }
}
