import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import {
  FormularzPojazdu,
  PojazdyService,
  Przebieg,
  Przejazd,
} from '../../core/pojazdy/pojazdy.service';
import { RaportyService } from '../../core/raporty/raporty.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadaneListy } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/** Zakres dat miesiąca `RRRR-MM`. */
export function zakresMiesiaca(miesiac: string): { od: string; do: string } {
  const [rok = 0, m = 0] = miesiac.split('-').map(Number);
  const ostatni = new Date(Date.UTC(rok, m, 0)).getUTCDate();
  return { od: `${miesiac}-01`, do: `${miesiac}-${String(ostatni).padStart(2, '0')}` };
}

/** Wpisy ewidencji przebiegu jednego miesiąca: przegląd, poprawki i wydruk (raport `pojazdy.przebieg`). */
@Component({
  selector: 'mkp-ewidencja-przebiegu',
  imports: [MatButtonModule, DataPipe, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 i18n>Ewidencja przebiegu</h2>
    <div class="pasek">
      <label>
        <ng-container i18n>Miesiąc</ng-container>
        <input
          type="month"
          [value]="miesiac()"
          (change)="zmienMiesiac($any($event.target).value)"
        />
      </label>
      <button mat-stroked-button type="button" [disabled]="trwa()" (click)="pobierzPdf()" i18n>
        Pobierz PDF
      </button>
      <mkp-dostosuj-widok zasob="pojazd.przebieg" (zapisano)="odswiezMetadane()" />
    </div>
    @if (blad(); as b) {
      <p class="blad" role="alert">{{ b.komunikat }}</p>
    }
    @if (dane(); as d) {
      @if (meta(); as m) {
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Wpisy przebiegu"
          i18n-aria-label
        >
          <table>
            <thead>
              <tr>
                @for (k of m.columns; track k.name) {
                  <th scope="col">{{ k.label }}</th>
                }
                <th scope="col" i18n>Czynności</th>
              </tr>
            </thead>
            <tbody>
              @for (w of d.wpisy; track w.id) {
                <tr>
                  @for (k of m.columns; track k.name) {
                    <td>{{ k.name === 'data' ? (w.data | data) : $any(w)[k.name] }}</td>
                  }
                  <td>
                    @if (w.zamkniety || !edycja()) {
                      <ng-container i18n>zamknięty</ng-container>
                    } @else {
                      <button mat-button type="button" (click)="edytowany.set(w)" i18n>
                        Zmień
                      </button>
                      <button mat-button type="button" [disabled]="trwa()" (click)="usun(w)" i18n>
                        Usuń
                      </button>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td [attr.colspan]="m.columns.length + 1" i18n>Brak wpisów w tym miesiącu.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <p>
          <ng-container i18n>Razem:</ng-container> <strong>{{ d.km }} km</strong>
        </p>
      }
    }
    @if (edytowany(); as w) {
      <section aria-label="Zmiana wpisu" i18n-aria-label>
        <h3 i18n>Zmiana wpisu</h3>
        <mkp-dynamic-form
          [pola]="formularz().pola"
          [uklad]="formularz().uklad?.uklad ?? null"
          [wartosci]="w"
          [bledySerwera]="bladWpisu()"
          [trwa]="trwa()"
          (zapisz)="zapisz(w, $event)"
        />
        <button mat-button type="button" (click)="edytowany.set(null)" i18n>Anuluj</button>
      </section>
    }
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class EwidencjaPrzebiegu {
  private readonly api = inject(PojazdyService);
  private readonly raporty = inject(RaportyService);
  private readonly potwierdzenie = inject(Potwierdzenie);

  readonly pojazdId = input.required<string>();
  readonly miesiacStartowy = input.required<string>();
  readonly formularz = input.required<FormularzPojazdu>();
  readonly edycja = input(false);
  /** Zmienia się po operacji na karcie (np. dodaniu przejazdu) — wymusza odczyt wpisów. */
  readonly wersja = input(0);
  readonly zmieniono = output();

  private readonly wybrany = signal<string | null>(null);
  protected readonly miesiac = computed(() => this.wybrany() ?? this.miesiacStartowy());
  protected readonly meta = signal<MetadaneListy | null>(null);
  protected readonly dane = signal<Przebieg | null>(null);
  protected readonly edytowany = signal<Przejazd | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladWpisu = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);

  constructor() {
    void this.odswiezMetadane();
    effect(() => {
      this.wersja();
      const [id, miesiac] = [this.pojazdId(), this.miesiac()];
      untracked(() => void this.wczytaj(id, miesiac));
    });
  }

  protected zmienMiesiac(wartosc: string): void {
    if (/^\d{4}-\d{2}$/.test(wartosc)) {
      this.wybrany.set(wartosc);
    }
  }

  protected async odswiezMetadane(): Promise<void> {
    await this.probuj(async () => this.meta.set(await this.api.metadanePrzebiegu()));
  }

  protected async zapisz(w: Przejazd, dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.bladWpisu.set(null);
    try {
      await this.api.zmienPrzejazd(this.pojazdId(), w.id, dane);
      this.edytowany.set(null);
      this.zmieniono.emit();
    } catch (err) {
      this.bladWpisu.set(
        mapujProblem(
          err,
          this.formularz().pola.map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  protected async usun(w: Przejazd): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Usunąć wpis z dnia ${w.data}:data:?`))) {
      return;
    }
    await this.probuj(async () => {
      await this.api.usunPrzejazd(this.pojazdId(), w.id);
      this.zmieniono.emit();
    });
  }

  protected async pobierzPdf(): Promise<void> {
    const zakres = zakresMiesiaca(this.miesiac());
    await this.probuj(async () => {
      const plik = await this.raporty.eksportuj('pojazdy.przebieg', 'pdf', {
        pojazd: this.pojazdId(),
        ...zakres,
      });
      this.zapiszPlik(plik.blob, plik.nazwa);
    });
  }

  protected zapiszPlik(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = nazwa;
    a.click();
    URL.revokeObjectURL(url);
  }

  private async wczytaj(id: string, miesiac: string): Promise<void> {
    const zakres = zakresMiesiaca(miesiac);
    await this.probuj(async () => {
      const dane = await this.api.przebieg(id, zakres.od, zakres.do);
      if (miesiac === this.miesiac()) {
        this.dane.set(dane);
      }
    });
  }

  private async probuj(akcja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await akcja();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
