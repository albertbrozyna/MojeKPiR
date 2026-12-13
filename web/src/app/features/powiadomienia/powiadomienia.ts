import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { problemZBledu } from '../../core/auth/problem';
import {
  Powiadomienie,
  PowiadomieniaService,
} from '../../core/powiadomienia/powiadomienia.service';

/**
 * Skrzynka powiadomień (ADR-057): własne powiadomienia użytkownika w aktywnej firmie. Link w powiadomieniu jest
 * ścieżką względną SPA (serwer odrzuca inne), więc nawigacja przez routerLink nie wychodzi poza aplikację.
 */
@Component({
  selector: 'mkp-powiadomienia',
  imports: [DatePipe, RouterLink, MatButtonModule, MatCardModule, MatCheckboxModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h2 mat-card-title i18n>Powiadomienia</h2></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <mat-checkbox
            [checked]="tylkoNieprzeczytane()"
            (change)="przelaczFiltr($event.checked)"
            i18n
            >Tylko nieprzeczytane</mat-checkbox
          >
          <button
            mat-button
            type="button"
            (click)="wszystkie()"
            [disabled]="api.nieprzeczytane() === 0"
            i18n
          >
            Oznacz wszystkie jako przeczytane
          </button>
          <a mat-button routerLink="/powiadomienia/preferencje" i18n>Preferencje</a>
        </div>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <ul>
          @for (p of pozycje(); track p.id) {
            <li
              [class.nowe]="!p.przeczytane"
              [attr.data-poziom]="p.poziom"
              data-testid="powiadomienie"
            >
              <strong>{{ p.tytul }}</strong>
              <div>{{ p.tresc }}</div>
              <small>{{ p.utworzonoO | date: 'dd.MM.yyyy HH:mm' }}</small>
              @if (p.link) {
                <a [routerLink]="p.link" i18n>Otwórz</a>
              }
              @if (!p.przeczytane) {
                <button mat-button type="button" (click)="oznacz(p)" i18n>Przeczytane</button>
              }
              <button mat-button type="button" (click)="usun(p)" i18n>Usuń</button>
            </li>
          } @empty {
            <li i18n>Brak powiadomień.</li>
          }
        </ul>
      </mat-card-content>
    </mat-card>
  `,
  styles:
    ':host { display: block; } .pasek { display: flex; gap: 16px; align-items: center; flex-wrap: wrap; } ul { list-style: none; padding: 0; } li { padding: 8px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); } li.nowe { border-left: 4px solid var(--mat-sys-primary); padding-left: 8px; } li[data-poziom="Pilne"] strong { color: var(--mat-sys-error); } .blad { color: var(--mat-sys-error); }',
})
export class PowiadomieniaStrona implements OnInit {
  protected readonly api = inject(PowiadomieniaService);

  protected readonly pozycje = signal<Powiadomienie[]>([]);
  protected readonly tylkoNieprzeczytane = signal(false);
  protected readonly blad = signal('');

  async ngOnInit(): Promise<void> {
    await this.odswiez();
  }

  protected async przelaczFiltr(wartosc: boolean): Promise<void> {
    this.tylkoNieprzeczytane.set(wartosc);
    await this.odswiez();
  }

  protected async oznacz(p: Powiadomienie): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.przeczytane(p.id);
      await this.odswiez();
    });
  }

  protected async wszystkie(): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.wszystkiePrzeczytane();
      await this.odswiez();
    });
  }

  protected async usun(p: Powiadomienie): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.usun(p.id);
      await this.odswiez();
    });
  }

  private async odswiez(): Promise<void> {
    await this.wykonaj(async () => {
      this.pozycje.set(await this.api.lista(this.tylkoNieprzeczytane()));
      await this.api.odswiezLicznik();
    });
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
