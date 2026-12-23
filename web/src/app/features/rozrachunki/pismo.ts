import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { FakturaWysylka } from '../faktury/faktura-wysylka';
import { Pismo, URL_PISMA } from './rozrachunki-modele';
import { WyliczeniePismaWidok } from './wyliczenie-pisma';

/** Wystawiona nota lub wezwanie: wyliczenie, PDF, wysyłka e-mailem i anulowanie z powodem. */
@Component({
  selector: 'mkp-pismo',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    FakturaWysylka,
    WyliczeniePismaWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title><ng-container i18n>Pismo</ng-container> {{ pismo()?.numer }}</h1>
      </mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of bledyPol(b); track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (pismo(); as p) {
          @if (p.anulowane) {
            <p role="note">
              <ng-container i18n>Pismo anulowane. Powód:</ng-container> {{ p.powodAnulowania }}
            </p>
          }
          <p>
            <ng-container i18n>Dłużnik:</ng-container> {{ p.dluznik.nazwa }} {{ p.dluznik.nip }},
            <ng-container i18n>wystawiono</ng-container> {{ p.dataWystawienia }}
          </p>
          <p class="tresc">{{ p.tresc }}</p>
          <mkp-wyliczenie-pisma [wyliczenie]="p" />
          <div class="pasek">
            @for (a of przyciski(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                (click)="wykonaj(a)"
              >
                {{ a.label }}
              </button>
            }
          </div>
          @if (anulowanie(); as a) {
            <form class="pasek" (ngSubmit)="anuluj(a)">
              <mat-form-field appearance="outline">
                <mat-label i18n>Powód anulowania</mat-label>
                <input matInput name="powod" maxlength="300" [(ngModel)]="powod" required />
              </mat-form-field>
              <button mat-stroked-button type="submit" [disabled]="trwa()">{{ a.label }}</button>
            </form>
          }
          @if (wysylka()) {
            <mkp-faktura-wysylka
              [zasobUrl]="url()"
              [zmianaJezyka]="false"
              (zamknij)="wysylka.set(false)"
            />
          }
        }
        <a mat-button routerLink="/windykacja" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .tresc {
      white-space: pre-line;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PismoEkran {
  private readonly http = inject(HttpClient);

  protected readonly pismo = signal<Pismo | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly wysylka = signal(false);
  protected readonly przyciski = computed(() => this.akcje().filter((a) => a.id !== 'anuluj'));
  protected readonly anulowanie = computed(
    () => this.akcje().find((a) => a.id === 'anuluj' && a.enabled) ?? null,
  );
  protected readonly url = computed(() => `${URL_PISMA}/${this.pismo()?.id}`);
  protected powod = '';
  private id = '';

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.id = p.get('id') ?? '';
        this.wysylka.set(false);
        void this.zapytaj(() => this.wczytaj());
      });
  }

  protected bledyPol(b: BladZSerwera): string[] {
    return [...Object.values(b.bledyPol).flat(), ...b.bledyOgolne];
  }

  protected async wykonaj(a: AkcjaZasobu): Promise<void> {
    if (a.id === 'wyslij_email') {
      this.wysylka.set(true);
    } else if (a.id === 'pdf') {
      await this.zapytaj(async () => {
        const blob = await firstValueFrom(this.http.get(a.href, { responseType: 'blob' }));
        this.zapiszPlik(blob, `${(this.pismo()?.numer ?? '').replace(/[^A-Za-z0-9_-]/g, '-')}.pdf`);
      });
    }
  }

  protected zapiszPlik(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = nazwa;
    link.click();
    URL.revokeObjectURL(url);
  }

  protected async anuluj(a: AkcjaZasobu): Promise<void> {
    await this.zapytaj(async () => {
      await firstValueFrom(this.http.post(a.href, { powod: this.powod }));
      this.wysylka.set(false);
      await this.wczytaj();
    });
  }

  private async wczytaj(): Promise<void> {
    const o = await firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<Pismo>>(`${URL_PISMA}/${this.id}`),
    );
    this.pismo.set(o.data);
    this.akcje.set(o._actions);
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await praca();
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
