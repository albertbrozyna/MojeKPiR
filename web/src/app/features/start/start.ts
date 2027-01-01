import { NgTemplateOutlet } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, resource } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { SessionService } from '../../core/auth/session.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { Ikona } from '../../shared/ui/ikona';
import { grupujMenu } from '../shell/grupy-menu';

interface PozycjaKarty {
  tekst: string;
  data: string | null;
  kwota: string | null;
  waluta: string;
  link: string | null;
  pilne: boolean;
}

interface KartaPulpitu {
  kod: string;
  tytul: string;
  rodzaj: string;
  podsumowanie: string | null;
  pozycje: PozycjaKarty[];
  pusto: string | null;
  link: string | null;
  tekstLinku: string | null;
  blad: boolean;
}

/** Pulpit: karty z serwera w kolejności układu użytkownika albo firmy (ADR-119); skróty do modułów powstają z menu. */
@Component({
  selector: 'mkp-start',
  imports: [
    NgTemplateOutlet,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    DataPipe,
    KwotaPipe,
    DostosujWidok,
    Ikona,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 i18n>Witaj w MojeKPiR</h1>
    @if (sesja.kontekst()?.firms?.length === 0) {
      <mat-card appearance="outlined">
        <mat-card-content class="zacznij">
          <p i18n>Zacznij od założenia firmy. Potem zobaczysz tu terminy i moduły.</p>
          <a mat-flat-button routerLink="/firma/nowa" i18n>Utwórz firmę</a>
        </mat-card-content>
      </mat-card>
    }
    @if (!sesja.kontekst()?.mfaEnabled) {
      <p class="mfa">
        <ng-container i18n>Konto chroni tylko hasło.</ng-container>&ngsp;<a
          routerLink="/konto/mfa"
          i18n
          >Włącz MFA</a
        >
      </p>
    }
    @if (karty.hasValue() && karty.value().length > 0) {
      <mkp-dostosuj-widok
        class="dostosuj"
        zasob="pulpit"
        [karty]="true"
        (zapisano)="karty.reload()"
      />
    }
    @if (karty.error()) {
      <p role="alert" i18n>Nie udało się pobrać pulpitu. Odśwież stronę.</p>
      <ng-container [ngTemplateOutlet]="moduly" />
    } @else if (karty.hasValue()) {
      <div class="karty">
        @for (k of karty.value(); track k.kod) {
          @if (k.rodzaj === 'moduly') {
            <ng-container [ngTemplateOutlet]="moduly" />
          } @else {
            <mat-card appearance="outlined" class="karta" [attr.data-karta]="k.kod">
              <mat-card-header>
                <h2 mat-card-title>{{ k.tytul }}</h2>
              </mat-card-header>
              <mat-card-content>
                @if (k.blad) {
                  <p role="alert" i18n>Nie udało się pobrać tej karty. Odśwież stronę.</p>
                }
                @if (k.podsumowanie; as p) {
                  <p>{{ p }}</p>
                }
                @if (k.pozycje.length > 0) {
                  <ul class="pozycje">
                    @for (p of k.pozycje; track $index) {
                      <li>
                        @if (p.data; as d) {
                          <time [attr.datetime]="d" [class.pilne]="p.pilne">{{ d | data }}</time>
                        }
                        <span class="tytul">
                          @if (p.link; as l) {
                            <a [routerLink]="l">{{ p.tekst }}</a>
                          } @else {
                            {{ p.tekst }}
                          }
                        </span>
                        @if (p.kwota; as kw) {
                          <span class="kwota">{{ kw | kwota: p.waluta }}</span>
                        }
                      </li>
                    }
                  </ul>
                } @else if (k.pusto; as tekst) {
                  <p>{{ tekst }}</p>
                }
                @if (k.link; as l) {
                  <a mat-button class="wszystkie" [routerLink]="l">{{ k.tekstLinku }}</a>
                }
              </mat-card-content>
            </mat-card>
          }
        } @empty {
          <ng-container [ngTemplateOutlet]="moduly" />
        }
      </div>
    }
    <ng-template #moduly>
      <div class="moduly">
        @for (g of grupy(); track g.nazwa) {
          <section [style.--odcien]="g.odcien">
            <h2><mkp-ikona [nazwa]="g.pozycje[0]?.ikona ?? null" />{{ g.nazwa }}</h2>
            <ul>
              @for (p of g.pozycje; track p.kod) {
                <li>
                  <a [routerLink]="p.sciezka">{{ p.etykieta }}</a>
                </li>
              }
            </ul>
          </section>
        }
      </div>
    </ng-template>
  `,
  styleUrl: './start.scss',
})
export class Start {
  protected readonly sesja = inject(SessionService);
  private readonly http = inject(HttpClient);

  protected readonly grupy = computed(() => grupujMenu(this.sesja.menu()));

  /** Bez aktywnej firmy nie ma kart, zostają skróty. */
  protected readonly karty = resource({
    params: () => this.sesja.kontekst()?.activeFirm?.id ?? '',
    loader: ({ params }) =>
      params
        ? firstValueFrom(this.http.get<KartaPulpitu[]>('/api/v1/me/pulpit'))
        : Promise.resolve([]),
  });
}
