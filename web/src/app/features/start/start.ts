import { ChangeDetectionStrategy, Component, computed, inject, resource } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { SessionService } from '../../core/auth/session.service';
import { KalendarzService } from '../../core/kalendarz/kalendarz.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { Ikona } from '../../shared/ui/ikona';
import { grupujMenu } from '../shell/grupy-menu';

const DNI = 45;
const NAJWYZEJ = 5;

/** Pulpit: najbliższe terminy i wejścia do modułów, które użytkownik ma w menu. */
@Component({
  selector: 'mkp-start',
  imports: [RouterLink, MatButtonModule, MatCardModule, DataPipe, KwotaPipe, Ikona],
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
    @if (maKalendarz()) {
      <mat-card appearance="outlined">
        <mat-card-header><h2 mat-card-title i18n>Najbliższe terminy</h2></mat-card-header>
        <mat-card-content>
          @if (terminy.error()) {
            <p role="alert" i18n>Nie udało się pobrać terminów. Odśwież stronę.</p>
          } @else if (terminy.hasValue()) {
            <ul class="terminy">
              @for (t of terminy.value(); track t.id) {
                <li>
                  <time [attr.datetime]="t.data">{{ t.data | data }}</time>
                  <span class="tytul">
                    @if (t.link; as l) {
                      <a [routerLink]="l">{{ t.tytul }}</a>
                    } @else {
                      {{ t.tytul }}
                    }
                  </span>
                  @if (t.kwota; as k) {
                    <span class="kwota">{{ k | kwota }}</span>
                  }
                </li>
              } @empty {
                <li i18n>W najbliższych tygodniach nic nie trzeba zrobić.</li>
              }
            </ul>
          }
          <a mat-button class="wszystkie" routerLink="/kalendarz" i18n>Cały kalendarz</a>
        </mat-card-content>
      </mat-card>
    }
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
  `,
  styleUrl: './start.scss',
})
export class Start {
  protected readonly sesja = inject(SessionService);
  private readonly kalendarz = inject(KalendarzService);

  protected readonly grupy = computed(() => grupujMenu(this.sesja.menu()));
  protected readonly maKalendarz = computed(() =>
    this.sesja.menu().some((p) => p.kod === 'kalendarz'),
  );

  protected readonly terminy = resource({
    params: () => (this.maKalendarz() ? this.sesja.kontekst()?.activeFirm?.id : undefined),
    loader: async () => {
      const dzis = new Date();
      const koniec = new Date(dzis);
      koniec.setDate(koniec.getDate() + DNI);
      const wpisy = await this.kalendarz.widok(iso(dzis), iso(koniec));
      return wpisy.filter((w) => !w.wykonany).slice(0, NAJWYZEJ);
    },
  });
}

function iso(d: Date): string {
  const dwie = (n: number) => `${n}`.padStart(2, '0');
  return `${d.getFullYear()}-${dwie(d.getMonth() + 1)}-${dwie(d.getDate())}`;
}
