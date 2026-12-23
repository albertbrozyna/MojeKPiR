import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

const URL = '/api/v1/kategorie-kosztow';

export interface KategoriaKosztu {
  /** `null` — kategoria wbudowana, której firma nie zmieniła. */
  id: string | null;
  kod: string;
  nazwa: string;
  poleKpir: string;
  procentVat: string;
  procentKup: string;
  aktywna: boolean;
  wbudowana: boolean;
  tlumaczenia?: Record<string, string> | null;
}

interface Metadane {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

/** Kategorie kosztów (05c): wbudowane z danych reguł, z możliwością nadpisania, przywrócenia i dodania własnych. */
@Component({
  selector: 'mkp-kategorie-kosztow',
  imports: [MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Kategorie kosztów</h1></mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        <div class="przewijanie">
          <table>
            <thead>
              <tr>
                <th i18n>Nazwa</th>
                <th i18n>Kolumna księgi</th>
                <th i18n>Odliczenie VAT</th>
                <th i18n>Koszt podatkowy</th>
                <th i18n>Stan</th>
                @if (edytowalne()) {
                  <th i18n>Działania</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (k of kategorie(); track k.kod) {
                <tr>
                  <td>{{ k.nazwa }}</td>
                  <td>{{ kolumna(k.poleKpir) }}</td>
                  <td>{{ k.procentVat }}%</td>
                  <td>{{ k.procentKup }}%</td>
                  <td>{{ stan(k) }}</td>
                  @if (edytowalne()) {
                    <td>
                      <button mat-button type="button" (click)="edytuj(k)" i18n>Zmień</button>
                      @if (k.wbudowana && k.id) {
                        <button mat-button type="button" (click)="przywroc(k)" i18n>
                          Przywróć domyślną
                        </button>
                      }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>

        @if (edytowalne()) {
          @if (edytowana(); as e) {
            <h2>{{ e.kod || nowaEtykieta }}</h2>
            <mkp-dostosuj-widok zasob="kategoria_kosztu.formularz" (zapisano)="przeladuj()" />
            <mkp-dynamic-form
              [pola]="polaFormularza()"
              [uklad]="meta()?.uklad?.uklad ?? null"
              [wartosci]="wartosci()"
              [bledySerwera]="bladFormularza()"
              (zapisz)="zapisz($event)"
            />
            <button mat-button type="button" (click)="edytowana.set(null)" i18n>Zamknij</button>
          } @else {
            <button mat-flat-button type="button" (click)="nowa()" i18n>Nowa kategoria</button>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .przewijanie {
      overflow-x: auto;
    }
    table {
      border-collapse: collapse;
      margin-bottom: 12px;
    }
    th,
    td {
      padding: 4px 12px;
      text-align: left;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KategorieKosztow {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly nowaEtykieta = $localize`Nowa kategoria`;
  protected readonly kategorie = signal<KategoriaKosztu[]>([]);
  protected readonly meta = signal<Metadane | null>(null);
  protected readonly edytowana = signal<Partial<KategoriaKosztu> | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);

  protected readonly edytowalne = computed(
    () => this.meta()?.pola.some((p) => p.editable) ?? false,
  );
  protected readonly wartosci = computed(
    () => ({ ...this.edytowana() }) as Record<string, unknown>,
  );
  /** Kodu istniejącej kategorii się nie zmienia — wiąże ją z dokumentami i wersją wbudowaną. */
  protected readonly polaFormularza = computed(() =>
    (this.meta()?.pola ?? []).map((p) =>
      p.name === 'kod' && this.edytowana()?.kod ? { ...p, editable: false } : p,
    ),
  );

  constructor() {
    void this.przeladuj();
  }

  protected kolumna(kod: string): string {
    const opcje = this.meta()?.pola.find((p) => p.name === 'poleKpir')?.options ?? [];
    return opcje.find((o) => o.value === kod)?.label ?? kod;
  }

  protected stan(k: KategoriaKosztu): string {
    if (!k.aktywna) {
      return $localize`Nieaktywna`;
    }
    if (!k.wbudowana) {
      return $localize`Własna`;
    }
    return k.id ? $localize`Zmieniona` : $localize`Domyślna`;
  }

  protected nowa(): void {
    this.bladFormularza.set(null);
    this.edytowana.set({ procentVat: '100', procentKup: '100', aktywna: true });
  }

  protected edytuj(k: KategoriaKosztu): void {
    this.bladFormularza.set(null);
    this.edytowana.set(k);
  }

  protected async przeladuj(): Promise<void> {
    try {
      const [meta, kategorie] = await Promise.all([
        firstValueFrom(this.http.get<Metadane>(`${URL}/metadane-formularza`)),
        firstValueFrom(this.http.get<KategoriaKosztu[]>(URL)),
      ]);
      this.meta.set(meta);
      this.kategorie.set(kategorie);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapisz(wartosci: Record<string, unknown>): Promise<void> {
    const e = this.edytowana();
    if (!e) {
      return;
    }
    const dane = {
      ...wartosci,
      kod: e.kod ?? wartosci['kod'],
      aktywna: wartosci['aktywna'] ?? false,
      tlumaczenia: e.tlumaczenia ?? null,
    };
    this.blad.set(null);
    try {
      await firstValueFrom(
        e.id ? this.http.put(`${URL}/${e.id}`, dane) : this.http.post(URL, dane),
      );
      this.edytowana.set(null);
      await this.przeladuj();
    } catch (err) {
      this.bladFormularza.set(
        mapujProblem(
          err,
          (this.meta()?.pola ?? []).map((p) => p.name),
        ),
      );
    }
  }

  protected async przywroc(k: KategoriaKosztu): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Przywrócić domyślne ustawienia kategorii`))) {
      return;
    }
    this.blad.set(null);
    try {
      await firstValueFrom(this.http.delete(`${URL}/${k.id}`));
      await this.przeladuj();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
