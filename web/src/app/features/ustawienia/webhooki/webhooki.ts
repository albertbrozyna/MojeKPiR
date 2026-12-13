import { DatePipe } from '@angular/common';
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
import { problemZBledu } from '../../../core/auth/problem';
import {
  DostawaWebhooka,
  StatusDostawy,
  Webhook,
  WebhookiService,
} from '../../../core/webhooki/webhooki.service';
import { FORMULARZ_STYLE } from '../../../shared/formularz.styles';
import { PotwierdzenieDialog } from '../../../shared/ui/potwierdzenie-dialog';

const STATUSY: StatusDostawy[] = [
  'Oczekuje',
  'Ponawianie',
  'Dostarczona',
  'Niepowodzenie',
  'Martwa',
];

/**
 * Webhooki wychodzące (ADR-055): lista subskrypcji, tworzenie/edycja, sekret podpisu pokazywany jednorazowo,
 * test-ping, rotacja sekretu oraz dziennik dostaw z ponawianiem. Adres musi być https i na liście hostów
 * dozwolonych przez administratora instalacji (`Akcje:Webhook:DozwoloneHosty`) — odrzuca go serwer.
 */
@Component({
  selector: 'mkp-webhooki',
  imports: [
    DatePipe,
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
      <mat-card-header><h1 mat-card-title i18n>Webhooki wychodzące</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Aplikacja wysyła żądanie POST (JSON, podpis HMAC-SHA256 w nagłówku X-MojeKpir-Signature
          oraz znacznik czasu X-MojeKpir-Timestamp) na adres HTTPS po wystąpieniu wybranych zdarzeń.
          Odbiorca powinien odrzucać żądania ze znacznikiem starszym niż 5 minut.
        </p>
        @if (sekret(); as s) {
          <div class="sekret" role="status">
            <p i18n>Sekret podpisu (pokazany tylko teraz — zapisz go po stronie odbiorcy):</p>
            <code data-testid="sekret">{{ s }}</code>
            <button mat-button type="button" (click)="sekret.set('')" i18n>Zamknij</button>
          </div>
        }
        <ul>
          @for (w of webhooki(); track w.id) {
            <li>
              <strong>{{ w.nazwa }}</strong> <code>{{ w.url }}</code>
              @if (!w.aktywna) {
                <em i18n>wyłączony</em>
              }
              <div class="typy">{{ w.typyZdarzen.join(', ') }}</div>
              <button mat-button type="button" (click)="edytuj(w)" i18n>Edytuj</button>
              <button mat-button type="button" (click)="ping(w)" i18n>Test</button>
              <button mat-button type="button" (click)="pokazDostawy(w)" i18n>Dostawy</button>
              <button mat-button type="button" (click)="rotuj(w)" i18n>Nowy sekret</button>
              <button mat-button type="button" (click)="usun(w)" i18n>Usuń</button>
            </li>
          } @empty {
            <li i18n>Brak webhooków.</li>
          }
        </ul>
        @if (komunikat()) {
          <p role="status" data-testid="komunikat">{{ komunikat() }}</p>
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header>
        <h2 mat-card-title>
          @if (edytowany(); as e) {
            <ng-container i18n>Edycja webhooka:</ng-container> {{ e.nazwa }}
          } @else {
            <ng-container i18n>Nowy webhook</ng-container>
          }
        </h2>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="zapisz()" novalidate>
          <mat-form-field appearance="outline">
            <mat-label i18n>Nazwa</mat-label>
            <input matInput formControlName="nazwa" maxlength="80" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Adres webhooka (https)</mat-label>
            <input matInput type="url" formControlName="url" maxlength="500" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Zdarzenia</mat-label>
            <mat-select formControlName="typyZdarzen" multiple>
              @for (t of typy(); track t) {
                <mat-option [value]="t">{{ t }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-checkbox formControlName="aktywna" i18n>Aktywny</mat-checkbox>
          <button mat-flat-button type="submit" [disabled]="form.invalid" i18n>Zapisz</button>
          @if (edytowany()) {
            <button mat-button type="button" (click)="anuluj()" i18n>Anuluj edycję</button>
          }
        </form>
      </mat-card-content>
    </mat-card>

    @if (wybrany(); as w) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <h2 mat-card-title><ng-container i18n>Dziennik dostaw:</ng-container> {{ w.nazwa }}</h2>
        </mat-card-header>
        <mat-card-content>
          <mat-form-field appearance="outline">
            <mat-label i18n>Status</mat-label>
            <mat-select [formControl]="filtr" (selectionChange)="odswiezDostawy()">
              <mat-option [value]="''" i18n>Wszystkie</mat-option>
              @for (s of statusy; track s) {
                <mat-option [value]="s">{{ s }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <button mat-button type="button" (click)="odswiezDostawy()" i18n>Odśwież</button>
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Dostawy webhooków"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <th i18n>Czas</th>
                  <th i18n>Zdarzenie</th>
                  <th i18n>Status</th>
                  <th i18n>Próby</th>
                  <th i18n>HTTP</th>
                  <th i18n>Odpowiedź</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                @for (d of dostawy(); track d.id) {
                  <tr data-testid="dostawa">
                    <td>{{ d.utworzonoO | date: 'dd.MM.yyyy HH:mm' }}</td>
                    <td>{{ d.typZdarzenia }}</td>
                    <td>{{ d.status }}</td>
                    <td>{{ d.proby }}</td>
                    <td>{{ d.kodHttp ?? '—' }}</td>
                    <td class="odpowiedz">{{ d.odpowiedz ?? '' }}</td>
                    <td>
                      @if (!d.test && (d.status === 'Martwa' || d.status === 'Niepowodzenie')) {
                        <button mat-button type="button" (click)="ponow(w, d)" i18n>Ponów</button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="7" i18n>Brak dostaw.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </mat-card-content>
      </mat-card>
    }
  `,
  styles:
    FORMULARZ_STYLE +
    ' :host { display: flex; flex-direction: column; gap: 16px; } .sekret { padding: 8px; border: 1px solid var(--mat-sys-outline); } .typy { font-size: 0.85em; opacity: 0.8; } table { width: 100%; border-collapse: collapse; } th, td { text-align: left; padding: 4px 8px; } .odpowiedz { max-width: 280px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }',
})
export class Webhooki implements OnInit {
  private readonly api = inject(WebhookiService);
  private readonly dialog = inject(MatDialog);

  protected readonly statusy = STATUSY;
  protected readonly webhooki = signal<Webhook[]>([]);
  protected readonly typy = signal<string[]>([]);
  protected readonly edytowany = signal<Webhook | null>(null);
  protected readonly wybrany = signal<Webhook | null>(null);
  protected readonly dostawy = signal<DostawaWebhooka[]>([]);
  protected readonly sekret = signal('');
  protected readonly komunikat = signal('');
  protected readonly blad = signal('');
  protected readonly filtr = new FormControl('', { nonNullable: true });

  protected readonly form = new FormGroup({
    nazwa: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    url: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^https:\/\/\S+$/)],
    }),
    typyZdarzen: new FormControl<string[]>([], {
      nonNullable: true,
      validators: [Validators.required, Validators.minLength(1)],
    }),
    aktywna: new FormControl(true, { nonNullable: true }),
  });

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      this.typy.set(await this.api.typyZdarzen());
      this.webhooki.set(await this.api.lista());
    });
  }

  protected edytuj(w: Webhook): void {
    this.edytowany.set(w);
    this.form.patchValue({
      nazwa: w.nazwa,
      url: w.url,
      typyZdarzen: w.typyZdarzen,
      aktywna: w.aktywna,
    });
  }

  protected anuluj(): void {
    this.edytowany.set(null);
    this.form.reset({ nazwa: '', url: '', typyZdarzen: [], aktywna: true });
  }

  protected async zapisz(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const dane = {
      nazwa: v.nazwa.trim(),
      url: v.url.trim(),
      typyZdarzen: v.typyZdarzen,
      aktywna: v.aktywna,
    };
    const e = this.edytowany();
    await this.wykonaj(async () => {
      if (e) {
        await this.api.zmien(e.id, dane);
      } else {
        this.sekret.set((await this.api.utworz(dane)).sekret);
      }
      this.anuluj();
      this.webhooki.set(await this.api.lista());
    });
  }

  protected async ping(w: Webhook): Promise<void> {
    await this.wykonaj(async () => {
      const d = await this.api.ping(w.id);
      this.komunikat.set(
        d.status === 'Dostarczona'
          ? $localize`Test zakończony powodzeniem (HTTP ${d.kodHttp}).`
          : $localize`Test nie powiódł się: ${d.kodHttp ?? d.odpowiedz ?? ''}.`,
      );
      if (this.wybrany()?.id === w.id) {
        await this.odswiezDostawy();
      }
    });
  }

  protected async pokazDostawy(w: Webhook): Promise<void> {
    this.wybrany.set(w);
    this.filtr.setValue('');
    await this.odswiezDostawy();
  }

  protected async odswiezDostawy(): Promise<void> {
    const w = this.wybrany();
    if (!w) {
      return;
    }
    await this.wykonaj(async () => {
      const status = this.filtr.value as StatusDostawy | '';
      this.dostawy.set(await this.api.dostawy(w.id, status || undefined));
    });
  }

  protected async ponow(w: Webhook, d: DostawaWebhooka): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.ponow(w.id, d.id);
      await this.odswiezDostawy();
    });
  }

  protected async rotuj(w: Webhook): Promise<void> {
    if (!(await this.potwierdz($localize`Wygenerować nowy sekret? Poprzedni przestanie działać`))) {
      return;
    }
    await this.wykonaj(async () => {
      this.sekret.set((await this.api.rotujSekret(w.id)).sekret);
    });
  }

  protected async usun(w: Webhook): Promise<void> {
    if (!(await this.potwierdz($localize`Usunąć webhook „${w.nazwa}” wraz z dziennikiem dostaw`))) {
      return;
    }
    await this.wykonaj(async () => {
      await this.api.usun(w.id);
      if (this.wybrany()?.id === w.id) {
        this.wybrany.set(null);
      }
      this.webhooki.set(await this.api.lista());
    });
  }

  private potwierdz(komunikat: string): Promise<boolean> {
    return firstValueFrom(
      this.dialog.open(PotwierdzenieDialog, { data: { komunikat: `${komunikat}?` } }).afterClosed(),
    ).then((v) => v === true);
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    this.komunikat.set('');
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
