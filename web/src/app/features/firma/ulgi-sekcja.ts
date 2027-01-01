import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { FirmaService, RodzajUlgi, Ulga } from '../../core/firma/firma.service';
import { mapujProblem } from '../../core/ui-engine/engine';
import { DataPipe } from '../../shared/pipes/data.pipe';

/** Ulgi firmy: lista, dodanie i zakończenie (backend nie udostępnia usuwania — ulga ma okres obowiązywania). */
@Component({
  selector: 'mkp-ulgi-sekcja',
  imports: [
    DataPipe,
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
      <mat-card-header
        ><h2 mat-card-title i18n>Ulgi i zawieszenie działalności</h2></mat-card-header
      >
      <mat-card-content>
        <p i18n>
          Zawieszenie kończy się dzień przed wznowieniem działalności. Od tych dat zależą składki
          ZUS, zaliczki na podatek i terminy w kalendarzu.
        </p>
        <ul>
          @for (u of ulgi(); track u.id) {
            <li>
              {{ u.nazwa }} — od {{ u.od | data
              }}{{ u.do ? ' do ' + (u.do | data) : ' (bezterminowo)' }}
              @if (!u.do) {
                <button mat-button type="button" (click)="zakoncz(u)" i18n>Zakończ</button>
              }
            </li>
          } @empty {
            <li i18n>Brak wpisów.</li>
          }
        </ul>
        <form [formGroup]="zakonczForm" class="inline" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Data zakończenia (dla „Zakończ”)</mat-label>
            <input matInput type="date" formControlName="doDnia" />
          </mat-form-field>
        </form>
        <form [formGroup]="form" (ngSubmit)="dodaj()" class="inline" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Rodzaj</mat-label>
            <mat-select formControlName="rodzaj">
              @for (r of rodzaje(); track r.kod) {
                <mat-option [value]="r.kod">{{ r.nazwa }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Od</mat-label>
            <input matInput type="date" formControlName="od" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Do (opcjonalnie)</mat-label>
            <input matInput type="date" formControlName="doDnia" />
          </mat-form-field>
          <button mat-stroked-button type="submit" i18n>Dodaj okres</button>
        </form>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .inline {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class UlgiSekcja implements OnInit {
  private readonly api = inject(FirmaService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly ulgi = signal<Ulga[]>([]);
  protected readonly rodzaje = signal<RodzajUlgi[]>([]);
  protected readonly blad = signal('');

  protected readonly form = this.fb.group({
    rodzaj: ['', Validators.required],
    od: ['', Validators.required],
    doDnia: [''],
  });
  protected readonly zakonczForm = this.fb.group({ doDnia: [''] });

  async ngOnInit(): Promise<void> {
    await Promise.all([this.odswiez(), this.wczytajRodzaje()]);
  }

  private async wczytajRodzaje(): Promise<void> {
    try {
      this.rodzaje.set(await this.api.listaRodzajowUlg());
    } catch (e) {
      this.blad.set(mapujProblem(e, []).komunikat);
    }
  }

  protected async dodaj(): Promise<void> {
    if (this.form.invalid) {
      this.blad.set($localize`Wybierz rodzaj ulgi i podaj datę początkową.`);
      return;
    }
    this.blad.set('');
    try {
      const { rodzaj, od, doDnia } = this.form.getRawValue();
      await this.api.dodajUlge(rodzaj.trim(), od, doDnia || null);
      this.form.reset();
      await this.odswiez();
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
  }

  protected async zakoncz(u: Ulga): Promise<void> {
    const { doDnia } = this.zakonczForm.getRawValue();
    if (!doDnia) {
      this.blad.set($localize`Podaj datę zakończenia ulgi.`);
      return;
    }
    this.blad.set('');
    try {
      await this.api.zakonczUlge(u.id, doDnia);
      await this.odswiez();
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
  }

  private async odswiez(): Promise<void> {
    try {
      this.ulgi.set(await this.api.listaUlg());
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
  }
}
