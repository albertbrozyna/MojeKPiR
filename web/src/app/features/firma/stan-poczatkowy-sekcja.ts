import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import {
  FirmaService,
  StanPoczatkowy,
  WartosciStanu,
  normalizujKwote,
} from '../../core/firma/firma.service';
import { mapujProblem } from '../../core/ui-engine/engine';

const POLA_KWOT = [
  ['przychodNarastajaco', 'Przychód narastająco'],
  ['kosztyNarastajaco', 'Koszty narastająco'],
  ['remanentPoczatkowy', 'Remanent początkowy'],
  ['zaliczkiPitZaplacone', 'Zaliczki PIT zapłacone'],
  ['nadwyzkaVatDoPrzeniesienia', 'Nadwyżka VAT do przeniesienia'],
  ['skladkiSpoleczneZaplacone', 'Składki społeczne zapłacone'],
  ['skladkiZdrowotneZaplacone', 'Składki zdrowotne zapłacone'],
] as const;

type PoleKwoty = (typeof POLA_KWOT)[number][0];

/** Stan początkowy: podgląd, zapis roboczy, zatwierdzenie i korekta (z powodem). Kwoty w PLN jako tekst. */
@Component({
  selector: 'mkp-stan-poczatkowy-sekcja',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Stan początkowy (PLN)</h2></mat-card-header>
      <mat-card-content>
        @if (stan(); as s) {
          <p role="status">
            <span i18n>Rok</span> {{ s.rok }} — <strong>{{ s.status }}</strong>,
            <span i18n>korekt:</span> {{ s.liczbaKorekt }}
            @if (s.ostatniaKorektaPowod) {
              ({{ s.ostatniaKorektaPowod }})
            }
          </p>
        } @else if (wczytano()) {
          <p i18n>Brak stanu początkowego — uzupełnij i zapisz.</p>
        }
        <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
          <div class="siatka">
            <mat-form-field appearance="outline">
              <mat-label i18n>Rok</mat-label>
              <input matInput type="number" formControlName="rok" />
            </mat-form-field>
            <button mat-stroked-button type="button" (click)="wczytajRok()" i18n>
              Wczytaj rok
            </button>
            @for (p of pola; track p[0]) {
              <mat-form-field appearance="outline">
                <mat-label>{{ p[1] }}</mat-label>
                <input matInput inputmode="decimal" [formControlName]="p[0]" autocomplete="off" />
              </mat-form-field>
            }
          </div>
          <h3 i18n>Straty z lat ubiegłych</h3>
          <div formArrayName="straty">
            @for (g of straty.controls; track g; let i = $index) {
              <div [formGroupName]="i" class="inline">
                <mat-form-field appearance="outline">
                  <mat-label i18n>Rok straty</mat-label>
                  <input matInput type="number" formControlName="rok" />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Kwota straty</mat-label>
                  <input matInput inputmode="decimal" formControlName="kwota" />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Odliczono</mat-label>
                  <input matInput inputmode="decimal" formControlName="odliczono" />
                </mat-form-field>
                <button mat-button type="button" (click)="usunStrate(i)" i18n>Usuń stratę</button>
              </div>
            }
          </div>
          <button mat-button type="button" (click)="dodajStrate()" i18n>Dodaj stratę</button>
          <mat-form-field appearance="outline" class="szeroki">
            <mat-label i18n>Uwagi</mat-label>
            <textarea matInput formControlName="uwagi" rows="2"></textarea>
          </mat-form-field>
          @if (zatwierdzony()) {
            <mat-form-field appearance="outline" class="szeroki">
              <mat-label i18n>Powód korekty</mat-label>
              <input matInput formControlName="powod" />
            </mat-form-field>
            <button mat-flat-button type="button" (click)="koryguj()" i18n>Zapisz korektę</button>
          } @else {
            <button mat-stroked-button type="submit" i18n>Zapisz roboczo</button>
            @if (stan()) {
              <button mat-flat-button type="button" (click)="zatwierdz()" i18n>Zatwierdź</button>
            }
          }
        </form>
        @if (komunikat()) {
          <p role="status">{{ komunikat() }}</p>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .siatka {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
      gap: 8px;
    }
    .inline {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .szeroki {
      display: block;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class StanPoczatkowySekcja implements OnInit {
  private readonly api = inject(FirmaService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly pola = POLA_KWOT;
  protected readonly stan = signal<StanPoczatkowy | null>(null);
  protected readonly wczytano = signal(false);
  protected readonly blad = signal('');
  protected readonly komunikat = signal('');
  protected readonly zatwierdzony = signal(false);

  protected readonly form = this.fb.group({
    rok: [0, [Validators.required, Validators.min(1)]],
    przychodNarastajaco: ['0'],
    kosztyNarastajaco: ['0'],
    remanentPoczatkowy: ['0'],
    zaliczkiPitZaplacone: ['0'],
    nadwyzkaVatDoPrzeniesienia: ['0'],
    skladkiSpoleczneZaplacone: ['0'],
    skladkiZdrowotneZaplacone: ['0'],
    straty: this.fb.array([] as ReturnType<StanPoczatkowySekcja['nowaStrata']>[]),
    uwagi: [''],
    powod: [''],
  });

  protected get straty(): FormArray {
    return this.form.controls.straty as unknown as FormArray;
  }

  async ngOnInit(): Promise<void> {
    try {
      this.ustaw(await this.api.pobierzStan());
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
    this.wczytano.set(true);
  }

  /** Wczytuje stan wskazanego w polu roku; brak stanu → czysty formularz dla tego roku. */
  protected async wczytajRok(): Promise<void> {
    const rok = this.form.controls.rok.value;
    if (!rok || this.form.controls.rok.invalid) {
      this.blad.set($localize`Podaj poprawny rok.`);
      return;
    }
    this.blad.set('');
    try {
      const stan = await this.api.pobierzStan(rok);
      if (stan) {
        this.ustaw(stan);
        return;
      }
      this.ustaw(null);
      this.straty.clear();
      this.form.reset({ rok });
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
  }

  protected dodajStrate(): void {
    this.straty.push(this.nowaStrata(0, '0', '0'));
  }

  protected usunStrate(i: number): void {
    this.straty.removeAt(i);
  }

  protected async zapisz(): Promise<void> {
    await this.wykonaj(async (rok, w) => this.api.zapiszStan(rok, w), $localize`Zapisano.`);
  }

  protected async zatwierdz(): Promise<void> {
    const rok = this.stan()?.rok;
    if (rok === undefined) {
      return;
    }
    await this.wykonaj(async () => this.api.zatwierdzStan(rok), $localize`Zatwierdzono.`, false);
  }

  protected async koryguj(): Promise<void> {
    const powod = this.form.controls.powod.value.trim();
    if (!powod) {
      this.blad.set($localize`Podaj powód korekty.`);
      return;
    }
    await this.wykonaj(
      async (rok, w) => this.api.korygujStan(rok, w, powod),
      $localize`Zapisano korektę.`,
    );
  }

  private async wykonaj(
    akcja: (rok: number, wartosci: WartosciStanu) => Promise<StanPoczatkowy>,
    sukces: string,
    walidujFormularz = true,
  ): Promise<void> {
    this.blad.set('');
    this.komunikat.set('');
    const rok = this.form.controls.rok.value;
    let wartosci: WartosciStanu | null = null;
    if (walidujFormularz) {
      wartosci = this.zbierz();
      if (!wartosci || this.form.controls.rok.invalid) {
        this.blad.set(
          $localize`Popraw dane: kwoty w formacie 123.45 (maks. 2 miejsca), podaj rok.`,
        );
        return;
      }
    }
    try {
      this.ustaw(await akcja(rok, wartosci as WartosciStanu));
      this.komunikat.set(sukces);
    } catch (err) {
      this.blad.set(mapujProblem(err, []).komunikat);
    }
  }

  private zbierz(): WartosciStanu | null {
    const v = this.form.getRawValue() as Record<PoleKwoty, string> & {
      straty: { rok: number; kwota: string; odliczono: string }[];
      uwagi: string;
    };
    const kwoty: Partial<Record<PoleKwoty, string>> = {};
    for (const [klucz] of POLA_KWOT) {
      const k = normalizujKwote(v[klucz]);
      if (k === null) {
        return null;
      }
      kwoty[klucz] = k;
    }
    const straty = [];
    for (const s of v.straty) {
      const kwota = normalizujKwote(String(s.kwota));
      const odliczono = normalizujKwote(String(s.odliczono));
      if (kwota === null || odliczono === null) {
        return null;
      }
      straty.push({ rok: Number(s.rok), kwota, odliczono });
    }
    return { ...(kwoty as Record<PoleKwoty, string>), straty, uwagi: v.uwagi.trim() || null };
  }

  private ustaw(stan: StanPoczatkowy | null): void {
    this.stan.set(stan);
    this.zatwierdzony.set(stan?.status === 'Zatwierdzony');
    if (!stan) {
      return;
    }
    const w = stan.wartosci;
    this.straty.clear();
    for (const s of w.straty) {
      this.straty.push(this.nowaStrata(s.rok, s.kwota, s.odliczono));
    }
    this.form.patchValue({
      rok: stan.rok,
      przychodNarastajaco: w.przychodNarastajaco,
      kosztyNarastajaco: w.kosztyNarastajaco,
      remanentPoczatkowy: w.remanentPoczatkowy,
      zaliczkiPitZaplacone: w.zaliczkiPitZaplacone,
      nadwyzkaVatDoPrzeniesienia: w.nadwyzkaVatDoPrzeniesienia,
      skladkiSpoleczneZaplacone: w.skladkiSpoleczneZaplacone,
      skladkiZdrowotneZaplacone: w.skladkiZdrowotneZaplacone,
      uwagi: w.uwagi ?? '',
      powod: '',
    });
  }

  private nowaStrata(rok: number, kwota: string, odliczono: string) {
    return this.fb.group({ rok: [rok], kwota: [kwota], odliczono: [odliczono] });
  }
}
