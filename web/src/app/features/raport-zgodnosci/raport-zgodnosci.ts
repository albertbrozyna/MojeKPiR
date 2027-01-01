import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { mapujProblem } from '../../core/ui-engine/engine';
import { formatujRozmiar } from '../../core/zalaczniki/zalaczniki.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import {
  RaportZgodnosci,
  RaportZgodnosciService,
  SekcjaRaportu,
  URL_RAPORT_ZGODNOSCI,
  WynikWeryfikacji,
  etykietaStatusuRaportu,
  wToku,
} from './raport-zgodnosci.service';

const ODSWIEZANIE_MS = 4000;

/** Raport zgodności dla kontroli: zlecenie paczki ZIP, lista, pobranie i weryfikacja kopii (ADR-108). */
@Component({
  selector: 'mkp-raport-zgodnosci',
  imports: [
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    DataPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Raport zgodności dla kontroli</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Paczka ZIP z danymi za wybrany okres, spisem plików (SHA-256) i podpisem. Pobranie wymaga
          potwierdzenia hasłem. Kopię można później sprawdzić, czy nie została zmieniona.
        </p>
        @if (blad(); as b) {
          <p class="blad" role="alert" data-testid="blad">{{ b }}</p>
        }
        <form (ngSubmit)="zlec()" class="zlecenie">
          <mat-form-field>
            <mat-label i18n>Od</mat-label>
            <input matInput type="date" name="od" [(ngModel)]="od" required />
          </mat-form-field>
          <mat-form-field>
            <mat-label i18n>Do</mat-label>
            <input matInput type="date" name="do" [(ngModel)]="doDnia" required />
          </mat-form-field>
          <fieldset>
            <legend i18n>Sekcje (domyślnie wszystkie dostępne)</legend>
            @for (s of sekcje(); track s.kod) {
              <mat-checkbox
                [checked]="wybrane().has(s.kod)"
                [disabled]="!s.dostepna"
                (change)="przelacz(s.kod)"
                >{{ s.nazwa }}</mat-checkbox
              >
            }
          </fieldset>
          <button mat-flat-button type="submit" [disabled]="zajety() || !od || !doDnia" i18n>
            Zleć raport
          </button>
        </form>

        <h2 i18n>Zlecone raporty</h2>
        @if (raporty().length === 0) {
          <p i18n>Brak raportów.</p>
        }
        <ul class="raporty">
          @for (r of raporty(); track r.id) {
            <li [attr.data-testid]="'raport-' + r.id">
              <strong>{{ r.od | data }} – {{ r.do | data }}</strong>
              <span class="status">{{ etykieta(r.status) }}</span>
              @if (r.status === 'Gotowy') {
                <span>
                  {{ r.liczbaPlikow }} <ng-container i18n>plików</ng-container>,
                  {{ rozmiar(r.rozmiar) }}
                  @if (!r.kompletny) {
                    · <ng-container i18n>niekompletny</ng-container>
                  }
                  @if (r.lancuchAudytuPoprawny === false) {
                    · <ng-container i18n>łańcuch audytu przerwany</ng-container>
                  }
                </span>
                <button mat-button type="button" (click)="pobierz(r)" i18n>Pobierz</button>
              }
              @if (r.status === 'Gotowy' || r.status === 'Wygasl') {
                <button mat-button type="button" (click)="weryfikujZapis(r)" i18n>
                  Sprawdź zapis
                </button>
              }
              @if (r.blad) {
                <span class="blad">{{ r.blad }}</span>
              }
            </li>
          }
        </ul>

        <h2 i18n>Sprawdź kopię pakietu</h2>
        <p i18n>Wskaż plik ZIP, aby porównać go ze skrótami i podpisem zapisanym w programie.</p>
        <input
          type="file"
          accept=".zip,application/zip"
          (change)="wybierzPlik($event)"
          aria-label="Plik ZIP do sprawdzenia"
          i18n-aria-label
          data-testid="plik-weryfikacji"
        />
        @if (wynik(); as w) {
          <div [class]="w.poprawny ? 'ok' : 'blad'" role="status" data-testid="wynik">
            @if (w.poprawny) {
              <ng-container i18n>Pakiet jest zgodny z zapisem</ng-container>
              ({{ w.sprawdzonoPlikow }} <ng-container i18n>plików</ng-container>).
            } @else {
              <ng-container i18n>Pakiet nie przeszedł weryfikacji.</ng-container>
              @if (!w.podpisPoprawny) {
                <ng-container i18n> Podpis niezgodny.</ng-container>
              }
              <ul>
                @for (p of w.problemy; track $index) {
                  <li>
                    {{ p.kod }}
                    @if (p.szczegol) {
                      : {{ p.szczegol }}
                    }
                  </li>
                }
              </ul>
            }
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class RaportZgodnosciEkran implements OnInit, OnDestroy {
  private readonly api = inject(RaportZgodnosciService);
  private readonly pliki = inject(PlikiZSerwera);
  private timer: ReturnType<typeof setTimeout> | null = null;
  private kluczIdempotencji = crypto.randomUUID();

  protected od = '';
  protected doDnia = '';
  protected readonly sekcje = signal<SekcjaRaportu[]>([]);
  protected readonly wybrane = signal<ReadonlySet<string>>(new Set());
  protected readonly raporty = signal<RaportZgodnosci[]>([]);
  protected readonly blad = signal<string | null>(null);
  protected readonly wynik = signal<WynikWeryfikacji | null>(null);
  protected readonly zajety = signal(false);
  protected readonly etykieta = etykietaStatusuRaportu;
  protected readonly rozmiar = (b: number | null) => (b == null ? '' : formatujRozmiar(b));
  protected readonly wToku = computed(() => this.raporty().some(wToku));

  async ngOnInit(): Promise<void> {
    await this.laduj(true);
  }

  ngOnDestroy(): void {
    if (this.timer) {
      clearTimeout(this.timer);
    }
  }

  protected przelacz(kod: string): void {
    const n = new Set(this.wybrane());
    if (!n.delete(kod)) {
      n.add(kod);
    }
    this.wybrane.set(n);
  }

  protected async zlec(): Promise<void> {
    this.zajety.set(true);
    this.blad.set(null);
    try {
      const wybrane = [...this.wybrane()];
      await this.api.zlec(
        this.od,
        this.doDnia,
        wybrane.length ? wybrane : null,
        this.kluczIdempotencji,
      );
      this.kluczIdempotencji = crypto.randomUUID();
      await this.odswiezListe();
    } catch (e) {
      this.blad.set(this.komunikat(e));
    } finally {
      this.zajety.set(false);
    }
  }

  protected async pobierz(r: RaportZgodnosci): Promise<void> {
    this.blad.set(null);
    try {
      await this.pliki.pobierz(
        `${URL_RAPORT_ZGODNOSCI}/${r.id}/plik`,
        r.nazwaPliku ?? 'raport-zgodnosci.zip',
      );
    } catch (e) {
      this.blad.set(this.komunikat(e));
    }
  }

  protected async weryfikujZapis(r: RaportZgodnosci): Promise<void> {
    this.blad.set(null);
    try {
      this.wynik.set(await this.api.weryfikuj(r.id));
    } catch (e) {
      this.blad.set(this.komunikat(e));
    }
  }

  protected async wybierzPlik(zdarzenie: Event): Promise<void> {
    const plik = (zdarzenie.target as HTMLInputElement).files?.[0];
    if (!plik) {
      return;
    }
    this.blad.set(null);
    try {
      this.wynik.set(await this.api.weryfikujPlik(plik));
    } catch (e) {
      this.wynik.set(null);
      this.blad.set(this.komunikat(e));
    }
  }

  private async laduj(pierwszy: boolean): Promise<void> {
    try {
      if (pierwszy) {
        this.sekcje.set(await this.api.sekcje());
        this.wybrane.set(
          new Set(
            this.sekcje()
              .filter((s) => s.dostepna)
              .map((s) => s.kod),
          ),
        );
      }
      await this.odswiezListe();
    } catch (e) {
      this.blad.set(this.komunikat(e));
    }
  }

  private async odswiezListe(): Promise<void> {
    this.raporty.set(await this.api.lista());
    if (this.timer) {
      clearTimeout(this.timer);
      this.timer = null;
    }
    if (this.wToku()) {
      this.timer = setTimeout(
        () => void this.odswiezListe().catch(() => undefined),
        ODSWIEZANIE_MS,
      );
    }
  }

  private komunikat(e: unknown): string {
    return mapujProblem(e, []).komunikat;
  }
}
