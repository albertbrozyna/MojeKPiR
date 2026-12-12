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
  MacierzKlienta,
  Powiazanie,
  WpisDostepu,
} from '../../core/biuro/biuro.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { komunikatBledu } from './komunikat';

/**
 * Powiązania z firmami klientów (zgoda obu stron) i macierz dostępu: grupa/osoba → rola firmy w granicach sufitu ustalonego przez klienta.
 * Zapis macierzy zastępuje wpisy klienta (serwer waliduje sufit i odrzuca rolę właściciela).
 */
@Component({
  selector: 'mkp-biuro-powiazania',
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
      <mat-card-header><h1 mat-card-title i18n>Powiązania z klientami</h1></mat-card-header>
      <mat-card-content>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <ul data-testid="powiazania">
          @for (p of powiazania(); track p.id) {
            <li>
              {{ p.klientNazwa ?? p.tenantId }} — {{ p.status }}
              @if (p.status === 'ZaproszoneBiuro') {
                <button mat-button type="button" (click)="akceptuj(p)" i18n>
                  Akceptuj zaproszenie
                </button>
              }
              @if (p.status !== 'Odwolane') {
                <button mat-button type="button" (click)="odwolaj(p)" i18n>Odwołaj</button>
              }
              @if (p.status === 'Aktywne') {
                <button mat-button type="button" (click)="wybierz(p)" i18n>Macierz dostępu</button>
              }
            </li>
          } @empty {
            <li i18n>Brak powiązań.</li>
          }
        </ul>
        <form [formGroup]="prosba" (ngSubmit)="popros()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Identyfikator firmy klienta</mat-label>
            <input matInput formControlName="tenantId" required />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="prosba.invalid" i18n>
            Poproś o dostęp
          </button>
        </form>
      </mat-card-content>
    </mat-card>

    @if (wybrana(); as m) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <h2 mat-card-title i18n>
            Dostęp do: {{ m.powiazanie.klientNazwa ?? m.powiazanie.tenantId }}
          </h2>
        </mat-card-header>
        <mat-card-content>
          <ul data-testid="wpisy">
            @for (w of wpisy(); track $index) {
              <li>
                {{ w.podmiotTyp }}: {{ nazwaPodmiotu(w) }} → {{ nazwaRoli(m, w.rolaId) }}
                <button mat-button type="button" (click)="usunWpis($index)" i18n>Usuń</button>
              </li>
            }
          </ul>
          <form [formGroup]="wpis" (ngSubmit)="dodajWpis()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label i18n>Podmiot</mat-label>
              <mat-select formControlName="podmiot">
                @for (g of grupy(); track g.id) {
                  <mat-option [value]="'Grupa:' + g.id">{{ g.nazwa }} (grupa)</mat-option>
                }
                @for (c of czlonkowie(); track c.userId) {
                  <mat-option [value]="'Osoba:' + c.userId">{{ c.email ?? c.userId }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Rola w firmie klienta</mat-label>
              <mat-select formControlName="rolaId">
                @for (r of m.powiazanie.dozwoloneRole; track r.rolaId) {
                  <mat-option [value]="r.rolaId">{{ r.nazwa }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <button mat-button type="submit" [disabled]="wpis.invalid" i18n>Dodaj wpis</button>
          </form>
          <button mat-flat-button type="button" (click)="zapisz(m)" i18n>Zapisz macierz</button>
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: [':host { display: block; }', FORMULARZ_STYLE],
})
export class BiuroPowiazania implements OnInit {
  private readonly api = inject(BiuroService);
  private readonly fb = inject(FormBuilder);
  private readonly biuroId = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  protected readonly powiazania = signal<Powiazanie[]>([]);
  protected readonly macierze = signal<MacierzKlienta[]>([]);
  protected readonly grupy = signal<GrupaBiura[]>([]);
  protected readonly czlonkowie = signal<CzlonekBiura[]>([]);
  protected readonly wybrana = signal<MacierzKlienta | null>(null);
  protected readonly wpisy = signal<WpisDostepu[]>([]);
  protected readonly blad = signal('');

  protected readonly prosba = this.fb.nonNullable.group({
    tenantId: ['', [Validators.required, Validators.pattern(/^[0-9a-fA-F-]{36}$/)]],
  });
  protected readonly wpis = this.fb.nonNullable.group({
    podmiot: ['', Validators.required],
    rolaId: ['', Validators.required],
  });

  async ngOnInit(): Promise<void> {
    await this.odswiez();
  }

  protected popros = () =>
    this.wykonaj(async () => {
      await this.api.popros(this.biuroId, this.prosba.controls.tenantId.value.trim());
      this.prosba.reset();
    });

  protected akceptuj = (p: Powiazanie) =>
    this.wykonaj(() => this.api.akceptujPowiazanie(this.biuroId, p.id));

  protected odwolaj = (p: Powiazanie) =>
    this.wykonaj(() => this.api.odwolajPowiazanie(this.biuroId, p.id));

  protected wybierz(p: Powiazanie): void {
    const m = this.macierze().find((x) => x.powiazanie.id === p.id) ?? null;
    this.wybrana.set(m);
    this.wpisy.set(m ? [...m.wpisy] : []);
  }

  protected dodajWpis(): void {
    const { podmiot, rolaId } = this.wpis.getRawValue();
    const [typ, id = ''] = podmiot.split(':');
    this.wpisy.update((l) => [
      ...l,
      { podmiotTyp: typ as WpisDostepu['podmiotTyp'], podmiotId: id, rolaId },
    ]);
    this.wpis.reset();
  }

  protected usunWpis(indeks: number): void {
    this.wpisy.update((l) => l.filter((_, i) => i !== indeks));
  }

  protected zapisz = (m: MacierzKlienta) =>
    this.wykonaj(async () => {
      const wynik = await this.api.ustawDostep(this.biuroId, m.powiazanie.tenantId, this.wpisy());
      this.wybrana.set(wynik);
    });

  protected nazwaPodmiotu(w: WpisDostepu): string {
    return w.podmiotTyp === 'Grupa'
      ? (this.grupy().find((g) => g.id === w.podmiotId)?.nazwa ?? w.podmiotId)
      : (this.czlonkowie().find((c) => c.userId === w.podmiotId)?.email ?? w.podmiotId);
  }

  protected nazwaRoli(m: MacierzKlienta, rolaId: string): string {
    return m.powiazanie.dozwoloneRole.find((r) => r.rolaId === rolaId)?.nazwa ?? rolaId;
  }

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
      const [p, m, g, c] = await Promise.all([
        this.api.powiazania(this.biuroId),
        this.api.macierz(this.biuroId),
        this.api.grupy(this.biuroId),
        this.api.czlonkowie(this.biuroId),
      ]);
      this.powiazania.set(p);
      this.macierze.set(m);
      this.grupy.set(g);
      this.czlonkowie.set(c);
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }
}
