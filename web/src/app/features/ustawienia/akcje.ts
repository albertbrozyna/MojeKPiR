import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import {
  AkcjaKatalogu,
  AkcjeService,
  DaneDostosowania,
  DostosowanieAkcji,
  STYLE_AKCJI,
  TypZasobuAkcji,
  ZakresDostosowania,
} from '../../core/akcje/akcje.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/**
 * Edytor dostosowań przycisków (ADR-047): wybór typu zasobu i akcji z katalogu serwera, zakres „ja” (tylko dla mnie)
 * albo „firma” (wymaga uprawnienia — serwer odrzuci resztę). Dostosowania zmieniają wygląd, nie uprawnienia.
 */
@Component({
  selector: 'mkp-akcje',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Przyciski i akcje</h1></mat-card-header>
      <mat-card-content>
        <mat-form-field appearance="outline">
          <mat-label i18n>Typ zasobu</mat-label>
          <mat-select [value]="typKod()" (selectionChange)="wybierzTyp($event.value)">
            @for (t of typy(); track t.kod) {
              <mat-option [value]="t.kod">{{ t.nazwa }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <ul>
          @for (a of akcje(); track a.kod) {
            <li>
              <button mat-button type="button" (click)="wybierzAkcje(a)">
                {{ a.etykieta }} <code>{{ a.kod }}</code>
              </button>
              @if (maDostosowanie(a.kod)) {
                <em i18n>dostosowana</em>
              }
            </li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    @if (akcja(); as a) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <h2 mat-card-title><ng-container i18n>Dostosowanie:</ng-container> {{ a.etykieta }}</h2>
        </mat-card-header>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
            <mat-form-field appearance="outline">
              <mat-label i18n>Zakres</mat-label>
              <mat-select formControlName="zakres" (selectionChange)="zaladujFormularz()">
                <mat-option value="ja" i18n>Tylko dla mnie</mat-option>
                <mat-option value="firma" i18n>Cała firma</mat-option>
              </mat-select>
            </mat-form-field>
            <mat-checkbox formControlName="ukryta" i18n>Ukryj przycisk</mat-checkbox>
            <mat-form-field appearance="outline">
              <mat-label i18n>Etykieta</mat-label>
              <input matInput formControlName="etykieta" maxlength="80" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Kolejność (mniejsza = wcześniej)</mat-label>
              <input matInput type="number" formControlName="kolejnosc" min="-1000" max="1000" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Grupa (menu „więcej”)</mat-label>
              <input matInput formControlName="grupa" maxlength="64" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Ikona (nazwa Material, np. send)</mat-label>
              <input matInput formControlName="ikona" maxlength="48" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Tekst potwierdzenia</mat-label>
              <input matInput formControlName="potwierdzenie" maxlength="300" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Skrót (np. Ctrl+Shift+K)</mat-label>
              <input matInput formControlName="skrot" maxlength="24" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Styl</mat-label>
              <mat-select formControlName="styl">
                <mat-option value="" i18n>Domyślny</mat-option>
                @for (s of style; track s) {
                  <mat-option [value]="s">{{ s }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <button mat-flat-button type="submit" i18n>Zapisz</button>
            @if (istniejace(); as e) {
              <button mat-button type="button" (click)="usun(e)" i18n>Przywróć domyślne</button>
            }
          </form>
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: FORMULARZ_STYLE + ' :host { display: flex; flex-direction: column; gap: 16px; }',
})
export class Akcje implements OnInit {
  private readonly api = inject(AkcjeService);
  private readonly potwierdzenie = inject(Potwierdzenie);
  protected readonly style = STYLE_AKCJI.filter((s) => s !== 'default');
  protected readonly typy = signal<TypZasobuAkcji[]>([]);
  protected readonly typKod = signal('');
  protected readonly akcja = signal<AkcjaKatalogu | null>(null);
  protected readonly dostosowania = signal<DostosowanieAkcji[]>([]);
  protected readonly blad = signal('');
  protected readonly akcje = computed(
    () => this.typy().find((t) => t.kod === this.typKod())?.akcje ?? [],
  );

  protected readonly form = new FormGroup({
    zakres: new FormControl<ZakresDostosowania>('ja', { nonNullable: true }),
    ukryta: new FormControl(false, { nonNullable: true }),
    etykieta: new FormControl('', { nonNullable: true }),
    kolejnosc: new FormControl<number | null>(null),
    grupa: new FormControl('', { nonNullable: true }),
    ikona: new FormControl('', { nonNullable: true }),
    potwierdzenie: new FormControl('', { nonNullable: true }),
    skrot: new FormControl('', { nonNullable: true }),
    styl: new FormControl('', { nonNullable: true }),
  });

  protected readonly istniejace = computed(() => this.znajdz(this.akcja()?.kod, this.zakresForm()));
  private readonly zakresForm = signal<ZakresDostosowania>('ja');

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const typy = await this.api.katalog();
      this.typy.set(typy);
      if (typy[0]) {
        await this.wybierzTyp(typy[0].kod);
      }
    });
  }

  protected async wybierzTyp(kod: string): Promise<void> {
    this.typKod.set(kod);
    this.akcja.set(null);
    await this.wykonaj(async () => this.dostosowania.set(await this.api.dostosowania(kod)));
  }

  protected wybierzAkcje(a: AkcjaKatalogu): void {
    this.akcja.set(a);
    this.zaladujFormularz();
  }

  protected maDostosowanie(kod: string): boolean {
    return this.dostosowania().some((d) => d.kodAkcji === kod);
  }

  protected zaladujFormularz(): void {
    const zakres = this.form.controls.zakres.value;
    this.zakresForm.set(zakres);
    const d = this.znajdz(this.akcja()?.kod, zakres);
    this.form.patchValue({
      ukryta: d?.ukryta ?? false,
      etykieta: d?.etykieta ?? '',
      kolejnosc: d?.kolejnosc ?? null,
      grupa: d?.grupa ?? '',
      ikona: d?.ikona ?? '',
      potwierdzenie: d?.potwierdzenie ?? '',
      skrot: d?.skrot ?? '',
      styl: d?.styl ?? '',
    });
  }

  protected async zapisz(): Promise<void> {
    const a = this.akcja();
    if (!a) {
      return;
    }
    const v = this.form.getRawValue();
    const dane: DaneDostosowania = {
      ukryta: v.ukryta,
      etykieta: pustyNaNull(v.etykieta),
      kolejnosc: v.kolejnosc,
      grupa: pustyNaNull(v.grupa),
      ikona: pustyNaNull(v.ikona),
      potwierdzenie: pustyNaNull(v.potwierdzenie),
      skrot: pustyNaNull(v.skrot),
      styl: pustyNaNull(v.styl),
    };
    const e = this.istniejace();
    await this.wykonaj(async () => {
      await (e
        ? this.api.zmien(e.id, dane)
        : this.api.utworz(v.zakres, this.typKod(), a.kod, dane));
      this.dostosowania.set(await this.api.dostosowania(this.typKod()));
    });
  }

  protected async usun(e: DostosowanieAkcji): Promise<void> {
    if (
      !(await this.potwierdzenie.zapytaj($localize`Przywrócić domyślne ustawienia tego przycisku?`))
    ) {
      return;
    }
    await this.wykonaj(async () => {
      await this.api.usun(e.id);
      this.dostosowania.set(await this.api.dostosowania(this.typKod()));
      this.zaladujFormularz();
    });
  }

  private znajdz(
    kod: string | undefined,
    zakres: ZakresDostosowania,
  ): DostosowanieAkcji | undefined {
    return kod
      ? this.dostosowania().find((d) => d.kodAkcji === kod && d.zakres === zakres)
      : undefined;
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    try {
      await akcja();
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (p.detail ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}

function pustyNaNull(v: string): string | null {
  const t = v.trim();
  return t === '' ? null : t;
}
