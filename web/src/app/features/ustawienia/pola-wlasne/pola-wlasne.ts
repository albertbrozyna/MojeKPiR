import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { BladZSerwera, mapujProblem } from '../../../core/ui-engine/engine';
import { DefinicjaFormularz, ZapisDefinicji } from './definicja-formularz';
import { Definicja, KatalogTypow } from './modele';

const NAZWY_POL_FORMULARZA = [
  'klucz',
  'etykieta',
  'typ',
  'grupa',
  'opcje',
  'domyslna',
  'przeszukiwalne',
];

/** Ekran zarządzania definicjami pól własnych (ADR-046): lista per encja, tworzenie, edycja, archiwizacja, przywracanie, kolejność. */
@Component({
  selector: 'mkp-pola-wlasne',
  imports: [
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatSelectModule,
    DefinicjaFormularz,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Pola własne</h1></mat-card-header>
      <mat-card-content>
        @if (katalog(); as k) {
          <div class="pasek">
            <mat-form-field appearance="outline">
              <mat-label i18n>Encja</mat-label>
              <mat-select [value]="typEncji()" (selectionChange)="zmienEncje($event.value)">
                @for (e of k.encje; track e.klucz) {
                  <mat-option [value]="e.klucz">{{ e.nazwa }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <mat-checkbox
              [checked]="zarchiwizowane()"
              (change)="przelaczArchiwum($event.checked)"
              i18n
            >
              Pokaż zarchiwizowane
            </mat-checkbox>
            <button mat-flat-button type="button" (click)="nowa()" i18n>Nowe pole</button>
          </div>
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Definicje pól własnych"
            i18n-aria-label
          >
            <table>
              <caption class="sr-only" i18n>
                Definicje pól własnych
              </caption>
              <thead>
                <tr>
                  <th scope="col" i18n>Etykieta</th>
                  <th scope="col" i18n>Klucz</th>
                  <th scope="col" i18n>Typ</th>
                  <th scope="col" i18n>Cechy</th>
                  <th scope="col" i18n>Akcje</th>
                </tr>
              </thead>
              <tbody>
                @for (d of definicje(); track d.id; let i = $index; let ostatnia = $last) {
                  <tr>
                    <td>{{ d.etykieta }}</td>
                    <td>
                      <code>{{ d.klucz }}</code>
                    </td>
                    <td>{{ nazwaTypu(d.typ) }}</td>
                    <td>{{ cechy(d) }}</td>
                    <td class="akcje">
                      @if (!d.zarchiwizowana) {
                        <button
                          mat-button
                          type="button"
                          [attr.aria-label]="'Przesuń wyżej: ' + d.etykieta"
                          [disabled]="i === 0 || trwa()"
                          (click)="przesun(i, -1)"
                        >
                          ↑
                        </button>
                        <button
                          mat-button
                          type="button"
                          [attr.aria-label]="'Przesuń niżej: ' + d.etykieta"
                          [disabled]="ostatnia || trwa()"
                          (click)="przesun(i, 1)"
                        >
                          ↓
                        </button>
                        <button
                          mat-button
                          type="button"
                          [attr.aria-label]="'Edytuj: ' + d.etykieta"
                          (click)="edytuj(d)"
                        >
                          <ng-container i18n>Edytuj</ng-container>
                        </button>
                        <button
                          mat-button
                          type="button"
                          [attr.aria-label]="'Archiwizuj: ' + d.etykieta"
                          [disabled]="trwa()"
                          (click)="zmienStan(d, 'archiwizuj')"
                        >
                          <ng-container i18n>Archiwizuj</ng-container>
                        </button>
                      } @else {
                        <button
                          mat-button
                          type="button"
                          [attr.aria-label]="'Przywróć: ' + d.etykieta"
                          [disabled]="trwa()"
                          (click)="zmienStan(d, 'przywroc')"
                        >
                          <ng-container i18n>Przywróć</ng-container>
                        </button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="5" i18n>Brak pól własnych.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    @if (formularz() && katalog(); as k) {
      <mat-card appearance="outlined">
        <mat-card-content>
          <mkp-definicja-formularz
            [katalog]="k"
            [typEncji]="typEncji()"
            [definicja]="edytowana()"
            [bledySerwera]="bladFormularza()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
            (anuluj)="zamknijFormularz()"
          />
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 16px;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 16px;
      align-items: center;
    }
    td,
    th {
      text-align: left;
      padding: 4px 8px;
    }
    .akcje {
      white-space: nowrap;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class PolaWlasne implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly katalog = signal<KatalogTypow | null>(null);
  protected readonly typEncji = signal('');
  protected readonly zarchiwizowane = signal(false);
  protected readonly definicje = signal<Definicja[]>([]);
  protected readonly formularz = signal(false);
  protected readonly edytowana = signal<Definicja | null>(null);
  protected readonly trwa = signal(false);
  protected readonly blad = signal('');
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);

  private readonly nazwyTypow = computed(
    () => new Map((this.katalog()?.typy ?? []).map((t) => [t.klucz, t.nazwa])),
  );

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const k = await firstValueFrom(this.http.get<KatalogTypow>('/api/v1/pola-wlasne/typy'));
      this.katalog.set(k);
      this.typEncji.set(k.encje[0]?.klucz ?? '');
      await this.odswiez();
    });
  }

  protected nazwaTypu(klucz: string): string {
    return this.nazwyTypow().get(klucz) ?? klucz;
  }

  protected cechy(d: Definicja): string {
    return [
      d.wymagane ? 'wymagane' : null,
      d.wrazliwe ? 'wrażliwe' : null,
      d.przeszukiwalne ? 'przeszukiwalne' : null,
    ]
      .filter((c) => c !== null)
      .join(', ');
  }

  protected async zmienEncje(klucz: string): Promise<void> {
    this.typEncji.set(klucz);
    this.zamknijFormularz();
    await this.wykonaj(() => this.odswiez());
  }

  protected async przelaczArchiwum(wartosc: boolean): Promise<void> {
    this.zarchiwizowane.set(wartosc);
    this.zamknijFormularz();
    await this.wykonaj(() => this.odswiez());
  }

  protected nowa(): void {
    this.edytowana.set(null);
    this.bladFormularza.set(null);
    this.formularz.set(true);
  }

  protected edytuj(d: Definicja): void {
    this.edytowana.set(d);
    this.bladFormularza.set(null);
    this.formularz.set(true);
  }

  protected zamknijFormularz(): void {
    this.formularz.set(false);
    this.edytowana.set(null);
    this.bladFormularza.set(null);
  }

  protected async zapisz(zapis: ZapisDefinicji): Promise<void> {
    this.trwa.set(true);
    this.bladFormularza.set(null);
    try {
      const d = this.edytowana();
      if (d) {
        await firstValueFrom(this.http.put(`/api/v1/pola-wlasne/definicje/${d.id}`, zapis.dane));
      } else {
        await firstValueFrom(
          this.http.post('/api/v1/pola-wlasne/definicje', zapis.dane, {
            headers: { 'Idempotency-Key': crypto.randomUUID() },
          }),
        );
      }
      this.zamknijFormularz();
      await this.odswiez();
    } catch (err) {
      this.bladFormularza.set(mapujProblem(err, NAZWY_POL_FORMULARZA));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async zmienStan(d: Definicja, akcja: 'archiwizuj' | 'przywroc'): Promise<void> {
    await this.wykonaj(async () => {
      await firstValueFrom(this.http.post(`/api/v1/pola-wlasne/definicje/${d.id}/${akcja}`, {}));
      await this.odswiez();
    });
  }

  /** Zamienia pozycję z sąsiednią i zapisuje całą kolejność aktywnych definicji encji. */
  protected async przesun(indeks: number, kierunek: -1 | 1): Promise<void> {
    const lista = [...this.definicje()];
    const cel = indeks + kierunek;
    if (cel < 0 || cel >= lista.length) {
      return;
    }
    [lista[indeks], lista[cel]] = [lista[cel]!, lista[indeks]!];
    await this.wykonaj(async () => {
      await firstValueFrom(
        this.http.put('/api/v1/pola-wlasne/definicje/kolejnosc', {
          typEncji: this.typEncji(),
          ids: lista.map((x) => x.id),
        }),
      );
      await this.odswiez();
    });
  }

  private async odswiez(): Promise<void> {
    if (this.typEncji() === '') {
      this.definicje.set([]);
      return;
    }
    this.definicje.set(
      await firstValueFrom(
        this.http.get<Definicja[]>('/api/v1/pola-wlasne/definicje', {
          params: { typEncji: this.typEncji(), zarchiwizowane: this.zarchiwizowane() },
        }),
      ),
    );
  }

  private async wykonaj(akcja: () => Promise<void>): Promise<void> {
    this.blad.set('');
    this.trwa.set(true);
    try {
      await akcja();
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    } finally {
      this.trwa.set(false);
    }
  }
}
