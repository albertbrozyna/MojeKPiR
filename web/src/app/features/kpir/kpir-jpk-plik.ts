import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { JpkService, PlikJpk, WynikWalidacji } from '../../core/kpir/jpk.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { ActionBar } from '../../shared/ui/action-bar';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/** Akcje pliku obsługiwane przez ekran (pobranie pliku, wynik walidacji, okno danych wysłania) — pozostałe `_actions` renderuje pasek akcji. */
export const AKCJE_EKRANU_JPK: ReadonlySet<string> = new Set([
  'pobierz',
  'waliduj',
  'zatwierdz',
  'oznacz-wyslany',
]);

export function etykietaStatusuJpk(status: string): string {
  switch (status) {
    case 'Wygenerowany':
      return $localize`Wygenerowany`;
    case 'Zatwierdzony':
      return $localize`Zatwierdzony`;
    case 'Wyslany':
      return $localize`Wysłany`;
    case 'Zastapiony':
      return $localize`Zastąpiony`;
    default:
      return status;
  }
}

export function etykietaCelu(cel: number): string {
  switch (cel) {
    case 0:
      return $localize`Na żądanie`;
    case 1:
      return $localize`Złożenie`;
    case 2:
      return $localize`Korekta`;
    default:
      return String(cel);
  }
}

const dzisiaj = (): string => new Date().toISOString().slice(0, 10);

/** Plik JPK_PKPIR: dane, ostrzeżenia, wynik walidacji XSD i operacje dostępne wg `GET kpir/jpk/{id}/akcje`. */
@Component({
  selector: 'mkp-kpir-jpk-plik',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    ActionBar,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Plik JPK</h1></mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (plik(); as p) {
          <dl>
            <dt i18n>Rodzaj</dt>
            <dd>{{ p.kodSystemowy }}</dd>
            <dt i18n>Okres</dt>
            <dd>{{ p.dataOd }} – {{ p.dataDo }}</dd>
            <dt i18n>Cel złożenia</dt>
            <dd>{{ cel(p) }}</dd>
            <dt i18n>Status</dt>
            <dd>{{ status(p) }}</dd>
            <dt i18n>Liczba wierszy</dt>
            <dd>{{ p.liczbaWierszy }}</dd>
            <dt i18n>Suma przychodów</dt>
            <dd>{{ p.sumaPrzychodow }}</dd>
            <dt i18n>Wygenerowano</dt>
            <dd>{{ p.wygenerowanoO }}</dd>
            @if (p.dataWyslania) {
              <dt i18n>Data wysłania</dt>
              <dd>{{ p.dataWyslania }} {{ p.numerReferencyjny }}</dd>
            }
            <dt i18n>Skrót SHA-256</dt>
            <dd class="skrot">{{ p.sha256 }}</dd>
          </dl>
          @if (p.ostrzezenia.length > 0) {
            <h2 i18n>Ostrzeżenia</h2>
            <ul>
              @for (o of p.ostrzezenia; track o) {
                <li>{{ o }}</li>
              }
            </ul>
          }
        }

        @if (walidacja(); as w) {
          <div role="status">
            @if (w.poprawny && w.skrotZgodny) {
              <p i18n>Plik zgodny ze schematem XSD, skrót zgodny z archiwum.</p>
            } @else {
              @if (!w.skrotZgodny) {
                <p class="blad" i18n>Skrót pliku różni się od zapisanego w archiwum.</p>
              }
              <ul>
                @for (e of w.bledy; track $index) {
                  <li class="blad">{{ e.linia }}:{{ e.pozycja }} — {{ e.komunikat }}</li>
                }
              </ul>
            }
          </div>
        }

        <div class="przyciski">
          @for (a of akcjeEkranu(); track a.id) {
            <button
              mat-stroked-button
              type="button"
              [disabled]="!a.enabled || trwa()"
              [attr.aria-describedby]="a.enabled ? null : 'powod-' + a.id"
              (click)="wykonajAkcje(a)"
            >
              {{ a.label }}
            </button>
            @if (!a.enabled && a.disabledReason) {
              <span class="powod" [id]="'powod-' + a.id">{{ a.disabledReason }}</span>
            }
          }
          @if (akcjeDodatkowe().length > 0) {
            <mkp-action-bar
              [akcje]="akcjeDodatkowe()"
              (wykonano)="zaladuj()"
              (blad)="blad.set($event)"
            />
          }
        </div>

        @if (pokazWyslanie()) {
          <form class="przyciski" (ngSubmit)="oznaczWyslany()">
            <mat-form-field appearance="outline">
              <mat-label i18n>Data wysłania</mat-label>
              <input matInput type="date" name="dataWysl" [(ngModel)]="dataWyslania" required />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Numer referencyjny</mat-label>
              <input matInput name="numerRef" maxlength="100" [(ngModel)]="numerReferencyjny" />
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="trwa() || !dataWyslania" i18n>
              Oznacz jako wysłany
            </button>
            <button mat-button type="button" (click)="pokazWyslanie.set(false)" i18n>Anuluj</button>
          </form>
        }
        <a mat-button routerLink="/kpir/jpk" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    dl {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
    }
    dt {
      font-weight: 500;
    }
    dd {
      margin: 0;
    }
    .skrot {
      overflow-wrap: anywhere;
    }
    .przyciski {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
      margin: 8px 0;
    }
    .powod {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KpirJpkPlik implements OnInit {
  private readonly api = inject(JpkService);
  private readonly route = inject(ActivatedRoute);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly plik = signal<PlikJpk | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly walidacja = signal<WynikWalidacji | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly pokazWyslanie = signal(false);
  protected dataWyslania = dzisiaj();
  protected numerReferencyjny = '';

  protected readonly akcjeEkranu = computed(() =>
    this.akcje().filter((a) => AKCJE_EKRANU_JPK.has(a.id)),
  );
  protected readonly akcjeDodatkowe = computed(() =>
    this.akcje().filter((a) => !AKCJE_EKRANU_JPK.has(a.id)),
  );

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected status(p: PlikJpk): string {
    return etykietaStatusuJpk(p.status);
  }

  protected cel(p: PlikJpk): string {
    return etykietaCelu(p.celZlozenia);
  }

  protected async zaladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      return;
    }
    try {
      const odp = await this.api.zAkcjami(id);
      this.plik.set(odp.data);
      this.akcje.set(odp._actions);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async wykonajAkcje(a: AkcjaZasobu): Promise<void> {
    const p = this.plik();
    if (!p) {
      return;
    }
    switch (a.id) {
      case 'pobierz':
        await this.wykonaj(async () => {
          const tresc = await this.api.pobierzTresc(p.id);
          this.zapiszPlik(tresc.blob, tresc.nazwa);
        });
        return;
      case 'waliduj':
        await this.wykonaj(async () => this.walidacja.set(await this.api.waliduj(p.id)));
        return;
      case 'zatwierdz':
        if (
          await this.potwierdzenie.zapytaj(
            a.confirm ?? $localize`Zatwierdzić plik JPK ${p.dataOd} – ${p.dataDo}`,
          )
        ) {
          await this.wykonaj(async () => {
            await this.api.zatwierdz(p.id);
            await this.zaladuj();
            this.komunikat.set($localize`Plik zatwierdzony.`);
          });
        }
        return;
      case 'oznacz-wyslany':
        this.pokazWyslanie.set(true);
        return;
    }
  }

  protected async oznaczWyslany(): Promise<void> {
    const p = this.plik();
    if (
      p &&
      (await this.potwierdzenie.zapytaj(
        $localize`Oznaczyć plik jako wysłany (zablokuje miesiące księgi objęte plikiem)`,
      ))
    ) {
      await this.wykonaj(async () => {
        const numer = this.numerReferencyjny.trim();
        await this.api.oznaczWyslany(p.id, this.dataWyslania, numer === '' ? null : numer);
        this.pokazWyslanie.set(false);
        await this.zaladuj();
        this.komunikat.set($localize`Plik oznaczony jako wysłany.`);
      });
    }
  }

  /** Pobranie pliku przez tymczasowy odnośnik (wydzielone, by testy mogły je podmienić). */
  protected zapiszPlik(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = nazwa;
    a.click();
    URL.revokeObjectURL(url);
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
