import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import {
  EwidencjeService,
  MetadaneFakturKasowych,
  MetodaKasowa,
} from '../../core/kpir/ewidencje.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';

/**
 * Ewidencja faktur kasowych (art. 24a ust. 1da ustawy o PIT) i znacznik metody kasowej roku (art. 14c): lista z metadanych
 * (`kpir.faktury_kasowe.lista`) oraz formularz metody kasowej (`kpir.metoda_kasowa.formularz`) — limit i termin z reguły serwera.
 */
@Component({
  selector: 'mkp-kpir-faktury-kasowe',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DynamicForm, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktury kasowe (PIT)</h1></mat-card-header>
      <mat-card-content>
        <h2 i18n>Metoda kasowa w roku {{ rok }}</h2>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (metoda(); as mk) {
          <p>
            @if (mk.stosowana) {
              <strong i18n>Stosowana</strong>
            } @else {
              <span i18n>Niezadeklarowana</span>
            }
            @if (mk.limitPrzychodow) {
              · <ng-container i18n>limit przychodów roku poprzedniego:</ng-container>
              {{ mk.limitPrzychodow }}
              · <ng-container i18n>termin oświadczenia:</ng-container> {{ mk.terminOswiadczenia }}
            }
          </p>
        }
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="kpir.metoda_kasowa.formularz" (zapisano)="wczytaj()" />
          </div>
          <mkp-dynamic-form
            [pola]="m.polaMetodyKasowej"
            [uklad]="m.ukladMetodyKasowej?.uklad ?? null"
            [wartosci]="metoda()"
            [bledySerwera]="bladMetody()"
            [trwa]="trwa()"
            (zapisz)="zapiszMetode($event)"
          />
          @if (metoda()?.stosowana) {
            <button mat-button type="button" (click)="usunMetode()" i18n>Usuń znacznik</button>
          }
          <h3 i18n>Księgowanie w dniu zapłaty</h3>
          <p i18n>
            Gdy metoda kasowa jest włączona, przychody i koszty z faktur między firmami trafiają do
            księgi w dniu zapłaty zapisanej w rozrachunkach. Po włączeniu albo usunięciu metody
            przelicz dokumenty, które są już w programie.
          </p>
          <button mat-stroked-button type="button" [disabled]="trwa()" (click)="przelicz()" i18n>
            Przelicz dokumenty roku
          </button>
          <a mat-button routerLink="/kpir/autoksiegowanie" i18n>Auto-księgowanie</a>
          @if (doWystornowania().length) {
            <p class="blad" role="alert">
              <ng-container i18n
                >Te dokumenty są już w księdze. Wystornuj ich zapisy i przelicz
                ponownie:</ng-container
              >
              {{ doWystornowania().join(', ') }}
            </p>
          }
        }

        <h2 i18n>Ewidencja faktur kasowych</h2>
        <div class="pasek">
          <a mat-flat-button routerLink="/kpir/faktury-kasowe/nowa" i18n>Nowa faktura</a>
          <a mat-stroked-button routerLink="/kpir/faktury-kasowe/z-rozrachunkow" i18n
            >Przepisz z rozrachunków</a
          >
          <mkp-dostosuj-widok
            zasob="kpir.faktury_kasowe.lista"
            (zapisano)="odswiez.update((n) => n + 1)"
          />
        </div>
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kpir/faktury-kasowe/metadane-listy"
            daneUrl="/api/v1/kpir/faktury-kasowe"
            kluczPreferencji="kpir-faktury-kasowe"
            linkWiersza="/kpir/faktury-kasowe"
            [domyslneFiltry]="domyslneFiltry"
          />
        }
        <a mat-button routerLink="/kpir/ewidencje" i18n>Ewidencje sprzedaży</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      margin-bottom: 12px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class KpirFakturyKasowe implements OnInit {
  private readonly api = inject(EwidencjeService);

  protected readonly rok = new Date().getFullYear();
  protected readonly odswiez = signal(0);
  protected readonly domyslneFiltry = { rok: String(this.rok) };
  protected readonly meta = signal<MetadaneFakturKasowych | null>(null);
  protected readonly metoda = signal<MetodaKasowa | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladMetody = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly doWystornowania = signal<string[]>([]);

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected async wczytaj(): Promise<void> {
    this.blad.set(null);
    try {
      const [meta, metoda] = await Promise.all([
        this.api.metadaneFaktur(),
        this.api.metodaKasowa(this.rok),
      ]);
      this.meta.set(meta);
      this.metoda.set(metoda);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapiszMetode(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.bladMetody.set(null);
    this.komunikat.set(null);
    try {
      this.metoda.set(await this.api.ustawMetodeKasowa(this.rok, dane));
      this.komunikat.set($localize`Metoda kasowa zapisana.`);
    } catch (err) {
      this.bladMetody.set(
        mapujProblem(
          err,
          (this.meta()?.polaMetodyKasowej ?? []).map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  protected async przelicz(): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      const wynik = await this.api.przeliczMetodeKasowa(this.rok);
      this.doWystornowania.set(wynik.doWystornowania);
      this.komunikat.set($localize`Sprawdzone dokumenty: ${wynik.dokumentow}.`);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async usunMetode(): Promise<void> {
    try {
      await this.api.usunMetodeKasowa(this.rok);
      this.metoda.set(await this.api.metodaKasowa(this.rok));
      this.komunikat.set($localize`Znacznik metody kasowej usunięty.`);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
