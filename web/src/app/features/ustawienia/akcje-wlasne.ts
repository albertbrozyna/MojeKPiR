import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';
import { AkcjaWlasna, AkcjeWlasneService } from '../../core/akcje/akcje-wlasne.service';
import { AkcjeService, TypZasobuAkcji } from '../../core/akcje/akcje.service';
import { problemZBledu } from '../../core/auth/problem';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { PotwierdzenieDialog } from '../../shared/ui/potwierdzenie-dialog';

const KOD = /^[a-z0-9][a-z0-9-]{0,62}$/;

/**
 * Edytor akcji własnych typu webhook (ADR-047, O-28c-2): lista, utworzenie, zmiana, usunięcie, rotacja sekretu.
 * Sekret podpisu (HMAC) jest pokazywany jednorazowo po utworzeniu/rotacji. Adres musi być https i na liście
 * dozwolonych hostów administratora (`Akcje:Webhook:DozwoloneHosty`) — odrzuca go serwer.
 */
@Component({
  selector: 'mkp-akcje-wlasne',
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
      <mat-card-header><h2 mat-card-title i18n>Akcje własne (webhook)</h2></mat-card-header>
      <mat-card-content>
        <p i18n>
          Przycisk wywołuje żądanie POST na podany adres HTTPS (podpis HMAC-SHA256). Adres musi
          należeć do hostów dozwolonych przez administratora instalacji.
        </p>
        @if (sekret(); as s) {
          <div class="sekret" role="status">
            <p i18n>
              Sekret podpisu (pokazany tylko teraz — zapisz go po stronie odbiorcy webhooka):
            </p>
            <code data-testid="sekret">{{ s }}</code>
            <button mat-button type="button" (click)="sekret.set('')" i18n>Zamknij</button>
          </div>
        }
        <ul>
          @for (a of akcje(); track a.id) {
            <li>
              <strong>{{ a.etykieta }}</strong> <code>{{ a.kod }}</code> ({{ a.typZasobu }})
              @if (!a.wlaczona) {
                <em i18n>wyłączona</em>
              }
              <button mat-button type="button" (click)="edytuj(a)" i18n>Edytuj</button>
              <button mat-button type="button" (click)="rotuj(a)" i18n>Nowy sekret</button>
              <button mat-button type="button" (click)="usun(a)" i18n>Usuń</button>
            </li>
          } @empty {
            <li i18n>Brak akcji własnych.</li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header>
        <h2 mat-card-title>
          @if (edytowana(); as e) {
            <ng-container i18n>Edycja akcji:</ng-container> {{ e.kod }}
          } @else {
            <ng-container i18n>Nowa akcja własna</ng-container>
          }
        </h2>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Typ zasobu</mat-label>
            <mat-select formControlName="typZasobu">
              @for (t of typy(); track t.kod) {
                <mat-option [value]="t.kod">{{ t.nazwa }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Kod (a-z, 0-9, myślnik)</mat-label>
            <input matInput formControlName="kod" maxlength="64" />
            @if (form.controls.kod.touched && form.controls.kod.invalid) {
              <mat-error i18n>Dozwolone: małe litery, cyfry i myślnik.</mat-error>
            }
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Etykieta przycisku</mat-label>
            <input matInput formControlName="etykieta" maxlength="80" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Adres webhooka (https)</mat-label>
            <input matInput type="url" formControlName="url" maxlength="500" />
          </mat-form-field>
          <mat-checkbox formControlName="wlaczona" i18n>Włączona</mat-checkbox>
          <button mat-flat-button type="submit" [disabled]="form.invalid" i18n>Zapisz</button>
          @if (edytowana()) {
            <button mat-button type="button" (click)="anuluj()" i18n>Anuluj edycję</button>
          }
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles:
    FORMULARZ_STYLE +
    ' :host { display: flex; flex-direction: column; gap: 16px; } .sekret { padding: 8px; border: 1px solid var(--mat-sys-outline); }',
})
export class AkcjeWlasne implements OnInit {
  private readonly api = inject(AkcjeWlasneService);
  private readonly katalog = inject(AkcjeService);
  private readonly dialog = inject(MatDialog);

  protected readonly akcje = signal<AkcjaWlasna[]>([]);
  protected readonly typy = signal<TypZasobuAkcji[]>([]);
  protected readonly edytowana = signal<AkcjaWlasna | null>(null);
  protected readonly sekret = signal('');
  protected readonly blad = signal('');

  protected readonly form = new FormGroup({
    typZasobu: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    kod: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(KOD)],
    }),
    etykieta: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    url: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^https:\/\/\S+$/)],
    }),
    wlaczona: new FormControl(true, { nonNullable: true }),
  });

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const typy = await this.katalog.katalog();
      this.typy.set(typy);
      if (typy[0]) {
        this.form.controls.typZasobu.setValue(typy[0].kod);
      }
      this.akcje.set(await this.api.lista());
    });
  }

  protected edytuj(a: AkcjaWlasna): void {
    this.edytowana.set(a);
    this.form.controls.kod.disable();
    this.form.patchValue({
      typZasobu: a.typZasobu,
      kod: a.kod,
      etykieta: a.etykieta,
      url: a.konfiguracja['url'] ?? '',
      wlaczona: a.wlaczona,
    });
  }

  protected anuluj(): void {
    this.edytowana.set(null);
    this.form.controls.kod.enable();
    this.form.patchValue({ kod: '', etykieta: '', url: '', wlaczona: true });
  }

  protected async zapisz(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const dane = {
      typZasobu: v.typZasobu,
      kod: v.kod,
      etykieta: v.etykieta.trim(),
      typHandlera: 'webhook',
      konfiguracja: { url: v.url.trim() },
      wlaczona: v.wlaczona,
    };
    const e = this.edytowana();
    await this.wykonaj(async () => {
      if (e) {
        await this.api.zmien(e.id, dane);
      } else {
        const wynik = await this.api.utworz(dane);
        this.sekret.set(wynik.sekret ?? '');
      }
      this.anuluj();
      this.akcje.set(await this.api.lista());
    });
  }

  protected async rotuj(a: AkcjaWlasna): Promise<void> {
    if (!(await this.potwierdz($localize`Wygenerować nowy sekret? Poprzedni przestanie działać`))) {
      return;
    }
    await this.wykonaj(async () => {
      const wynik = await this.api.rotujSekret(a.id);
      this.sekret.set(wynik.sekret ?? '');
    });
  }

  protected async usun(a: AkcjaWlasna): Promise<void> {
    if (!(await this.potwierdz($localize`Usunąć akcję „${a.etykieta}”`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.api.usun(a.id);
      this.akcje.set(await this.api.lista());
    });
  }

  private potwierdz(komunikat: string): Promise<boolean> {
    return firstValueFrom(
      this.dialog.open(PotwierdzenieDialog, { data: { komunikat: `${komunikat}?` } }).afterClosed(),
    ).then((v) => v === true);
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
          : (p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}
