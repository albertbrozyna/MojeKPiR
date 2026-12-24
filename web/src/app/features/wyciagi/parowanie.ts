import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { URL_PAROWANIE, URL_TRANSAKCJE } from './parowanie-modele';

/** Transakcje bankowe do dopasowania (11b-2, układ `wyciagi.transakcje`); domyślnie tylko te, które czekają. */
@Component({
  selector: 'mkp-parowanie',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Dopasowanie przelewów</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Program podpowiada, której faktury, składki albo podatku dotyczy przelew. Wybierz przelew,
          żeby zobaczyć propozycje.
        </p>
        <button mat-flat-button type="button" [disabled]="trwa()" (click)="jednoznaczne()" i18n>
          Dopasuj wszystkie pewne
        </button>
        <a mat-button routerLink="/wyciagi" i18n>Import wyciągów</a>
        <a mat-button routerLink="/wyciagi/parowanie/ustawienia" i18n>Ustawienia dopasowania</a>
        @if (wynik(); as w) {
          <p role="status" i18n>
            Sprawdzone przelewy: {{ w.sprawdzono }}, dopasowane: {{ w.dopasowano }}.
          </p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        <mkp-dostosuj-widok zasob="wyciagi.transakcje" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            [metadaneUrl]="url + '/metadane-listy'"
            [daneUrl]="url"
            kluczPreferencji="wyciagi-transakcje"
            [domyslneFiltry]="domyslne"
            linkWiersza="/wyciagi/transakcje"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class Parowanie {
  private readonly http = inject(HttpClient);

  protected readonly url = URL_TRANSAKCJE;
  protected readonly domyslne = { stan: 'Nowa' };
  protected readonly odswiez = signal(0);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly wynik = signal<{ sprawdzono: number; dopasowano: number } | null>(null);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }

  protected async jednoznaczne(): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.wynik.set(null);
    try {
      this.wynik.set(
        await firstValueFrom(
          this.http.post<{ sprawdzono: number; dopasowano: number }>(
            `${URL_PAROWANIE}/jednoznaczne`,
            {},
          ),
        ),
      );
      this.ponow();
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
