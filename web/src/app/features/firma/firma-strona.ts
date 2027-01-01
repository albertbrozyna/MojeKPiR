import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { UkladModel } from '../../core/uklady/uklad-model';
import { StanPoczatkowySekcja } from './stan-poczatkowy-sekcja';
import { UlgiSekcja } from './ulgi-sekcja';
import { PodatnikSekcja } from './podatnik-sekcja';
import { DataPipe } from '../../shared/pipes/data.pipe';

interface MetadaneFormularza {
  pola: MetadanePola[];
  uklad?: { uklad: UkladModel } | null;
}

interface Ustawienie {
  rodzaj: string;
  obowiazujeOd: string;
  wartosc: string;
}

interface Rachunek {
  id: string;
  iban: string;
  ibanMaskowany: string;
  nazwaBanku: string | null;
  waluta: string;
  domyslny: boolean;
  rachunekVat: boolean;
}

/** Nazwy rodzajów ustawień → trasy zapisu (kontrakt API: jedna trasa na rodzaj osi czasu). */
const TRASY: Record<string, { trasa: string; etykieta: string }> = {
  FormaOpodatkowania: { trasa: 'forma-opodatkowania', etykieta: $localize`Forma opodatkowania` },
  StatusVat: { trasa: 'status-vat', etykieta: $localize`Status VAT` },
  OkresVat: { trasa: 'okres-vat', etykieta: $localize`Okres rozliczenia VAT` },
  KasowyVat: { trasa: 'kasowy-vat', etykieta: $localize`Kasowy VAT` },
  OkresZaliczekPit: { trasa: 'okres-zaliczek-pit', etykieta: $localize`Okres zaliczek PIT` },
  MetodaKosztow: { trasa: 'metoda-kosztow', etykieta: $localize`Metoda ujmowania kosztów` },
  StawkaRyczaltu: { trasa: 'stawka-ryczaltu', etykieta: $localize`Domyślna stawka ryczałtu` },
  RejestracjaVatUe: { trasa: 'rejestracja-vat-ue', etykieta: $localize`Rejestracja do VAT-UE` },
};

/** Wartości ustawień czytelne dla człowieka; nieznany kod pokazujemy bez zmian. */
const WARTOSCI: Record<string, string> = {
  Skala: $localize`Skala podatkowa`,
  Liniowy: $localize`Podatek liniowy`,
  Ryczalt: $localize`Ryczałt`,
  CzynnyPodatnik: $localize`Czynny podatnik`,
  ZwolnionyPodmiotowo: $localize`Zwolniony ze względu na obrót`,
  ZwolnionyPrzedmiotowo: $localize`Zwolniony ze względu na rodzaj sprzedaży`,
  Miesieczny: $localize`Miesięczny`,
  Kwartalny: $localize`Kwartalny`,
  Memorialowa: $localize`Memoriałowa`,
  Uproszczona: $localize`Uproszczona`,
  tak: $localize`Tak`,
  nie: $localize`Nie`,
};

export function etykietaWartosciUstawienia(rodzaj: string, wartosc: string): string {
  return rodzaj === 'StawkaRyczaltu'
    ? etykietaStawkiRyczaltu(wartosc)
    : (WARTOSCI[wartosc] ?? wartosc);
}

/** Kod stawki z reguł → zapis dla człowieka, np. `8_5` → 8,5%; stawka z progiem ma dwie wartości. */
export function etykietaStawkiRyczaltu(kod: string): string {
  const zProgiem: Record<string, string> = { '8_5_12_5': '8,5% / 12,5%', '8_5_15': '8,5% / 15%' };
  return zProgiem[kod] ?? `${kod.replace('_', ',')}%`;
}

/** Pola odpowiedzi profilu, które nie są częścią żądania zapisu (`UzupelnijDaneFirmyDane`). */
const POLA_TYLKO_DO_ODCZYTU = ['id', 'kompletna'];

@Component({
  selector: 'mkp-firma-strona',
  imports: [
    DataPipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    DynamicForm,
    DostosujWidok,
    UlgiSekcja,
    PodatnikSekcja,
    StanPoczatkowySekcja,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Dane firmy</h1></mat-card-header>
      <mat-card-content>
        @if (gotowy()) {
          <mkp-dostosuj-widok zasob="firma.formularz" (zapisano)="przeladujUklad()" />
          <mkp-dynamic-form
            [pola]="pola()"
            [uklad]="uklad()"
            [wartosci]="profil()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            (zapisz)="zapiszProfil($event)"
          />
          @if (komunikat()) {
            <p role="status">{{ komunikat() }}</p>
          }
        } @else if (blad()) {
          <p class="blad" role="alert">{{ blad()?.komunikat }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Ustawienia podatkowe</h2></mat-card-header>
      <mat-card-content>
        @for (r of rodzaje(); track r) {
          <section>
            <h3>{{ etykieta(r) }}</h3>
            <ul>
              @for (u of historia(r); track u.obowiazujeOd) {
                <li>od {{ u.obowiazujeOd | data }}: {{ wartosc(r, u.wartosc) }}</li>
              } @empty {
                <li i18n>Brak wpisów.</li>
              }
            </ul>
            <form
              [formGroup]="ustawienieForm"
              (ngSubmit)="zapiszUstawienie(r)"
              class="inline"
              novalidate
            >
              <mat-form-field appearance="outline">
                <mat-label i18n>Wartość</mat-label>
                <mat-select formControlName="wartosc">
                  @for (w of slownik()[r] ?? []; track w) {
                    <mat-option [value]="w">{{ wartosc(r, w) }}</mat-option>
                  }
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label i18n>Obowiązuje od</mat-label>
                <input matInput type="date" formControlName="odDnia" />
              </mat-form-field>
              <button mat-stroked-button type="submit" i18n>Dopisz zmianę</button>
            </form>
          </section>
        }
        @if (bladUstawienia()) {
          <p class="blad" role="alert">{{ bladUstawienia() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Rachunki bankowe</h2></mat-card-header>
      <mat-card-content>
        <ul>
          @for (r of rachunki(); track r.id) {
            <li>
              {{ r.iban }} ({{ r.waluta }}){{ r.nazwaBanku ? ', ' + r.nazwaBanku : '' }}
              @if (r.domyslny) {
                <strong i18n>domyślny</strong>
              }
              <button mat-button type="button" (click)="usunRachunek(r)" i18n>Usuń</button>
            </li>
          } @empty {
            <li i18n>Brak rachunków.</li>
          }
        </ul>
        <form [formGroup]="rachunekForm" (ngSubmit)="dodajRachunek()" class="inline" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>IBAN</mat-label>
            <input matInput formControlName="iban" autocomplete="off" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa banku</mat-label>
            <input matInput formControlName="nazwaBanku" />
          </mat-form-field>
          <button mat-stroked-button type="submit" i18n>Dodaj rachunek</button>
        </form>
        @if (bladRachunki()) {
          <p class="blad" role="alert">{{ bladRachunki() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mkp-podatnik-sekcja />
    <mkp-ulgi-sekcja />
    <mkp-stan-poczatkowy-sekcja />
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 16px;
    }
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
export class FirmaStrona implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly uklad = signal<UkladModel | null>(null);
  protected readonly profil = signal<Record<string, unknown> | null>(null);
  protected readonly gotowy = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal('');
  protected readonly slownik = signal<Record<string, string[]>>({});
  protected readonly ustawienia = signal<Ustawienie[]>([]);
  protected readonly bladUstawienia = signal('');
  protected readonly rachunki = signal<Rachunek[]>([]);
  protected readonly bladRachunki = signal('');
  protected readonly rodzaje = signal<string[]>([]);

  protected readonly ustawienieForm = this.fb.group({
    wartosc: ['', Validators.required],
    odDnia: ['', Validators.required],
  });
  protected readonly rachunekForm = this.fb.group({
    iban: ['', Validators.required],
    nazwaBanku: [''],
  });

  async ngOnInit(): Promise<void> {
    try {
      const [meta, profil, slownik] = await Promise.all([
        firstValueFrom(this.http.get<MetadaneFormularza>('/api/v1/firma/metadane-formularza')),
        firstValueFrom(this.http.get<Record<string, unknown>>('/api/v1/firma')),
        firstValueFrom(
          this.http.get<Record<string, string[]>>('/api/v1/firma/ustawienia-podatkowe/slownik'),
        ),
      ]);
      this.pola.set(meta.pola);
      this.uklad.set(meta.uklad?.uklad ?? null);
      this.profil.set(profil);
      this.slownik.set(slownik);
      this.rodzaje.set(Object.keys(slownik).filter((k) => k in TRASY));
      this.gotowy.set(true);
      await Promise.all([this.odswiezUstawienia(), this.odswiezRachunki()]);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async przeladujUklad(): Promise<void> {
    const meta = await firstValueFrom(
      this.http.get<MetadaneFormularza>('/api/v1/firma/metadane-formularza'),
    );
    this.pola.set(meta.pola);
    this.uklad.set(meta.uklad?.uklad ?? null);
  }

  protected etykieta(rodzaj: string): string {
    return TRASY[rodzaj]?.etykieta ?? rodzaj;
  }

  protected wartosc(rodzaj: string, wartosc: string): string {
    return etykietaWartosciUstawienia(rodzaj, wartosc);
  }

  protected historia(rodzaj: string): Ustawienie[] {
    return this.ustawienia().filter((u) => u.rodzaj === rodzaj);
  }

  protected async zapiszProfil(payload: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set('');
    try {
      // Pola spoza formularza (np. kody PKD, adres działalności) zachowujemy z aktualnego profilu.
      const obecny = Object.fromEntries(
        Object.entries(this.profil() ?? {}).filter(([k]) => !POLA_TYLKO_DO_ODCZYTU.includes(k)),
      );
      const zapisany = await firstValueFrom(
        this.http.put<Record<string, unknown>>('/api/v1/firma', { ...obecny, ...payload }),
      );
      this.profil.set(zapisany);
      this.komunikat.set($localize`Zapisano.`);
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          this.pola().map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  protected async zapiszUstawienie(rodzaj: string): Promise<void> {
    const trasa = TRASY[rodzaj]?.trasa;
    if (!trasa || this.ustawienieForm.invalid) {
      this.bladUstawienia.set($localize`Wybierz wartość i datę obowiązywania.`);
      return;
    }
    this.bladUstawienia.set('');
    try {
      const { wartosc, odDnia } = this.ustawienieForm.getRawValue();
      await firstValueFrom(
        this.http.post(`/api/v1/firma/ustawienia-podatkowe/${trasa}`, { odDnia, wartosc }),
      );
      this.ustawienieForm.reset();
      await this.odswiezUstawienia();
    } catch (err) {
      this.bladUstawienia.set(mapujProblem(err, []).komunikat);
    }
  }

  protected async dodajRachunek(): Promise<void> {
    if (this.rachunekForm.invalid) {
      this.bladRachunki.set($localize`Podaj numer IBAN.`);
      return;
    }
    this.bladRachunki.set('');
    try {
      const { iban, nazwaBanku } = this.rachunekForm.getRawValue();
      await firstValueFrom(
        this.http.post(
          '/api/v1/firma/rachunki',
          { iban, nazwaBanku: nazwaBanku || null, domyslny: false, rachunekVat: false },
          { headers: { 'Idempotency-Key': crypto.randomUUID() } },
        ),
      );
      this.rachunekForm.reset();
      await this.odswiezRachunki();
    } catch (err) {
      this.bladRachunki.set(mapujProblem(err, []).komunikat);
    }
  }

  protected async usunRachunek(r: Rachunek): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Usunąć rachunek bankowy?`))) {
      return;
    }
    this.bladRachunki.set('');
    try {
      await firstValueFrom(this.http.delete(`/api/v1/firma/rachunki/${r.id}`));
      await this.odswiezRachunki();
    } catch (err) {
      this.bladRachunki.set(mapujProblem(err, []).komunikat);
    }
  }

  private async odswiezUstawienia(): Promise<void> {
    this.ustawienia.set(
      await firstValueFrom(
        this.http.get<Ustawienie[]>('/api/v1/firma/ustawienia-podatkowe/historia'),
      ),
    );
  }

  private async odswiezRachunki(): Promise<void> {
    this.rachunki.set(await firstValueFrom(this.http.get<Rachunek[]>('/api/v1/firma/rachunki')));
  }
}
