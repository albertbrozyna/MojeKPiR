import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { MetadanePrzelewow, URL_PACZKI } from './przelewy-modele';

const URL = `${URL_PACZKI}/ustawienia`;

interface Ustawienia extends Record<string, unknown> {
  rachunekZusMaskowany: string | null;
  poziomy: Record<string, string>;
}

/** Ochrona przelewów, wagi wyników sprawdzenia, format i rachunek ZUS (układ `przelewy.ustawienia`). */
@Component({
  selector: 'mkp-przelewy-ustawienia',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Ustawienia przelewów</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Te ustawienia chronią przed zapłatą na podmieniony rachunek. Zapisanie zmian wymaga
          ponownego potwierdzenia tożsamości.
        </p>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (zapisano()) {
          <p role="status" i18n>Zapisano.</p>
        }
        @if (rachunekZus(); as r) {
          <p>
            <ng-container i18n>Zapisany rachunek składkowy ZUS:</ng-container> {{ r }}
            @if (edytowalne()) {
              <button mat-button type="button" [disabled]="trwa()" (click)="usunRachunek()" i18n>
                Usuń rachunek ZUS
              </button>
            }
          </p>
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="przelewy.ustawienia" (zapisano)="wczytaj()" />
          <mkp-dynamic-form
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            (zapisz)="zapisz($event)"
          />
        }
        <a mat-button routerLink="/przelewy" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PrzelewyUstawienia implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly meta = signal<MetadanePrzelewow | null>(null);
  protected readonly wartosci = signal<Ustawienia>({ rachunekZusMaskowany: null, poziomy: {} });
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly zapisano = signal(false);
  protected readonly rachunekZus = computed(() => this.wartosci().rachunekZusMaskowany);
  protected readonly edytowalne = computed(() => this.meta()?.pola.some((p) => p.editable));

  ngOnInit(): void {
    void this.wczytaj();
  }

  protected wczytaj(): Promise<void> {
    return this.zapytaj(async () => {
      const [meta, wartosci] = await Promise.all([
        firstValueFrom(this.http.get<MetadanePrzelewow>(`${URL}/metadane-formularza`)),
        firstValueFrom(this.http.get<Ustawienia>(URL)),
      ]);
      this.wartosci.set(wartosci);
      this.meta.set(meta);
    });
  }

  protected zapisz(dane: Record<string, unknown>): Promise<void> {
    return this.zapytaj(async () => {
      const dotad: Partial<Ustawienia> = { ...this.wartosci() };
      delete dotad.rachunekZusMaskowany; // API odrzuca nieznane pola
      // Pola ukryte układem zostają bez zmian; `null` = wszystkie wagi wracają do domyślnych.
      const poziomy = dane['poziomy'];
      const wynik = await firstValueFrom(
        this.http.put<Ustawienia>(URL, {
          ...dotad,
          ...dane,
          poziomy: poziomy === null ? {} : { ...dotad.poziomy, ...(poziomy as object | undefined) },
        }),
      );
      this.wartosci.set(wynik);
      this.zapisano.set(true);
    });
  }

  protected async usunRachunek(): Promise<void> {
    if (await this.potwierdzenie.zapytaj($localize`Usunąć zapisany rachunek składkowy ZUS?`)) {
      await this.zapisz({ rachunekZus: '' });
    }
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    if (this.trwa()) {
      return;
    }
    this.trwa.set(true);
    this.zapisano.set(false);
    this.blad.set(null);
    try {
      await praca();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}
