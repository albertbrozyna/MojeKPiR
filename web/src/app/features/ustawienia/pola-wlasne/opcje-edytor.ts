import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { DeskryptorOpcji, StanOpcji, WierszOpcji, deskryptory, pustyWiersz } from './opcje-schema';

/** Edytor opcji typu pola budowany ze schematu opcji (JSON Schema) typu z katalogu — nowy typ pola nie wymaga zmian w SPA. */
@Component({
  selector: 'mkp-opcje-edytor',
  imports: [
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (opisy().length > 0) {
      <fieldset>
        <legend i18n>Opcje typu pola</legend>
        @for (d of opisy(); track d.nazwa) {
          @switch (d.rodzaj) {
            @case ('logiczna') {
              <mat-checkbox
                [checked]="stan()[d.nazwa] === true"
                (change)="ustaw(d, $event.checked)"
                >{{ d.etykieta }}</mat-checkbox
              >
            }
            @case ('listaObiektow') {
              <div role="group" [attr.aria-label]="d.etykieta" class="lista">
                <strong>{{ d.etykieta }}</strong>
                @for (w of wiersze(d); track $index; let i = $index) {
                  <div class="wiersz">
                    @for (k of d.kolumny; track k.nazwa) {
                      <mat-form-field appearance="outline">
                        <mat-label>{{ k.etykieta }} ({{ i + 1 }})</mat-label>
                        <input
                          matInput
                          [value]="w[k.nazwa] ?? ''"
                          [attr.maxlength]="k.maxLength"
                          (input)="zmienWiersz(d, i, k, $any($event.target).value)"
                        />
                      </mat-form-field>
                    }
                    <button
                      mat-button
                      type="button"
                      (click)="usunWiersz(d, i)"
                      [attr.aria-label]="'Usuń pozycję ' + (i + 1)"
                      i18n-aria-label
                    >
                      <ng-container i18n>Usuń</ng-container>
                    </button>
                  </div>
                }
                <button mat-stroked-button type="button" (click)="dodajWiersz(d)" i18n>
                  Dodaj pozycję
                </button>
              </div>
            }
            @default {
              @if (d.nazwa === 'encja' && cele().length > 0) {
                <mat-form-field appearance="outline">
                  <mat-label>{{ d.etykieta }}</mat-label>
                  <mat-select
                    [value]="stan()[d.nazwa]"
                    [required]="d.wymagane"
                    (selectionChange)="ustaw(d, $event.value)"
                  >
                    @for (c of cele(); track c) {
                      <mat-option [value]="c">{{ c }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
              } @else {
                <mat-form-field appearance="outline">
                  <mat-label>{{ d.etykieta }}</mat-label>
                  <input
                    matInput
                    [type]="d.rodzaj === 'calkowita' ? 'number' : 'text'"
                    [attr.inputmode]="d.rodzaj === 'liczba' ? 'decimal' : null"
                    [value]="stan()[d.nazwa]"
                    [required]="d.wymagane"
                    [attr.maxlength]="d.maxLength"
                    [attr.min]="d.min"
                    [attr.max]="d.max"
                    (input)="ustaw(d, $any($event.target).value)"
                  />
                </mat-form-field>
              }
            }
          }
        }
      </fieldset>
    }
  `,
  styles: `
    fieldset {
      border: 0;
      padding: 0;
      margin: 0;
      display: flex;
      flex-direction: column;
      gap: 8px;
    }
    legend {
      font: var(--mat-sys-title-small);
      margin-bottom: 8px;
    }
    .wiersz {
      display: flex;
      gap: 8px;
      align-items: center;
    }
    .lista {
      display: flex;
      flex-direction: column;
      gap: 4px;
    }
  `,
})
export class OpcjeEdytor {
  /** JSON Schema opcji typu z katalogu. */
  readonly schemat = input<unknown>(null);
  /** Dozwolone encje docelowe referencji (`celeReferencji` z katalogu). */
  readonly celeReferencji = input<string[]>([]);
  readonly stan = model<StanOpcji>({});

  protected readonly opisy = computed(() => deskryptory(this.schemat()));
  protected readonly cele = computed(() => this.celeReferencji());

  protected wiersze(d: DeskryptorOpcji): WierszOpcji[] {
    return (this.stan()[d.nazwa] as WierszOpcji[] | undefined) ?? [];
  }

  protected ustaw(d: DeskryptorOpcji, wartosc: string | boolean): void {
    this.stan.update((s) => ({ ...s, [d.nazwa]: wartosc }));
  }

  protected zmienWiersz(
    d: DeskryptorOpcji,
    indeks: number,
    kolumna: DeskryptorOpcji,
    wartosc: string,
  ): void {
    this.stan.update((s) => ({
      ...s,
      [d.nazwa]: this.wiersze(d).map((w, i) =>
        i === indeks ? { ...w, [kolumna.nazwa]: wartosc } : w,
      ),
    }));
  }

  protected dodajWiersz(d: DeskryptorOpcji): void {
    this.stan.update((s) => ({ ...s, [d.nazwa]: [...this.wiersze(d), pustyWiersz(d.kolumny)] }));
  }

  protected usunWiersz(d: DeskryptorOpcji, indeks: number): void {
    this.stan.update((s) => ({ ...s, [d.nazwa]: this.wiersze(d).filter((_, i) => i !== indeks) }));
  }
}
