import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { AdminService, Rola } from '../../core/admin/admin.service';
import { BiuroService, Powiazanie, WpisDziennika } from '../../core/biuro/biuro.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { komunikatBledu } from '../biuro/komunikat';

/**
 * „Dostęp biura” — strona właściciela firmy: zgody na dostęp biur rachunkowych (zaproszenie biura, zatwierdzenie prośby z sufitem ról,
 * odwołanie), zaproszenie klienta zewnętrznego (rola tylko do odczytu) i dziennik działań operatorów biura w tej firmie.
 */
@Component({
  selector: 'mkp-dostep-biura',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Dostęp biura rachunkowego</h1></mat-card-header>
      <mat-card-content>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <ul data-testid="powiazania">
          @for (p of powiazania(); track p.id) {
            <li>
              {{ p.biuroNazwa ?? p.biuroId }} — {{ p.status }}
              @if (p.status === 'Zadane') {
                <button mat-button type="button" (click)="zatwierdz(p)" i18n>
                  Zatwierdź (sufit: {{ nazwyRol() }})
                </button>
              }
              @if (p.status !== 'Odwolane') {
                <button mat-button type="button" (click)="odwolaj(p)" i18n>Odwołaj dostęp</button>
              }
            </li>
          } @empty {
            <li i18n>Żadne biuro nie ma dostępu do tej firmy.</li>
          }
        </ul>
        <form [formGroup]="zaproszenie" (ngSubmit)="zaprosBiuro()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Identyfikator biura</mat-label>
            <input matInput formControlName="biuroId" required />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="zaproszenie.invalid" i18n>
            Zaproś biuro
          </button>
        </form>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header
        ><h2 mat-card-title i18n>Klient zewnętrzny (tylko odczyt)</h2></mat-card-header
      >
      <mat-card-content>
        <form [formGroup]="klient" (ngSubmit)="zaprosKlienta()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>E-mail klienta</mat-label>
            <input matInput type="email" formControlName="email" required />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="klient.invalid" i18n>Zaproś</button>
        </form>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Dziennik dostępu biura</h2></mat-card-header>
      <mat-card-content>
        <ul data-testid="dziennik">
          @for (w of dziennik(); track w.id) {
            <li>{{ w.occurredAt | date: 'short' }} — {{ w.action }} ({{ w.outcome }})</li>
          } @empty {
            <li i18n>Brak działań operatorów biura.</li>
          }
        </ul>
      </mat-card-content>
    </mat-card>
  `,
  styles: [':host { display: block; }', FORMULARZ_STYLE],
})
export class DostepBiura implements OnInit {
  private readonly api = inject(BiuroService);
  private readonly admin = inject(AdminService);
  private readonly fb = inject(FormBuilder);

  protected readonly powiazania = signal<Powiazanie[]>([]);
  protected readonly dziennik = signal<WpisDziennika[]>([]);
  protected readonly role = signal<Rola[]>([]);
  protected readonly blad = signal('');

  protected readonly zaproszenie = this.fb.nonNullable.group({
    biuroId: ['', [Validators.required, Validators.pattern(/^[0-9a-fA-F-]{36}$/)]],
  });
  protected readonly klient = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
  });

  async ngOnInit(): Promise<void> {
    await this.odswiez();
  }

  /** Sufit proponowany przy zatwierdzeniu: role firmy inne niż Owner (nigdy nie można nadać roli właściciela). */
  protected sufit(): string[] {
    return this.role()
      .filter((r) => !(r.systemowa && r.nazwa === 'Owner'))
      .map((r) => r.id);
  }

  protected nazwyRol(): string {
    return this.role()
      .filter((r) => !(r.systemowa && r.nazwa === 'Owner'))
      .map((r) => r.nazwa)
      .join(', ');
  }

  protected zaprosBiuro = () =>
    this.wykonaj(async () => {
      await this.api.zaprosBiuro(this.zaproszenie.controls.biuroId.value.trim(), this.sufit());
      this.zaproszenie.reset();
    });

  protected zatwierdz = (p: Powiazanie) =>
    this.wykonaj(() => this.api.zatwierdz(p.id, this.sufit()));

  protected odwolaj = (p: Powiazanie) => this.wykonaj(() => this.api.odwolajFirmy(p.id));

  protected zaprosKlienta = () =>
    this.wykonaj(async () => {
      await this.api.zaprosKlienta(this.klient.controls.email.value.trim());
      this.klient.reset();
    });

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
      const [p, d, r] = await Promise.all([
        this.api.powiazaniaFirmy(),
        this.api.dziennik(),
        this.admin.role(),
      ]);
      this.powiazania.set(p);
      this.dziennik.set(d);
      this.role.set(r);
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }
}
