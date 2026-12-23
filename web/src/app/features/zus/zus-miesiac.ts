import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  MetadaneFormularzaZus,
  SkladkiZus,
  etykietaStatusuZus,
  etykietaWariantuZus,
  komunikatOstrzezeniaZus,
} from './zus-modele';

const URL = '/api/v1/zus/skladki';

/** Składki ZUS miesiąca: wyliczenie z serwera, zatwierdzenie i korekty (układ `zus.skladki`). */
@Component({
  selector: 'mkp-zus-miesiac',
  imports: [DatePipe, RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Składki ZUS</ng-container> {{ skladki()?.miesiac }}
          @if (skladki(); as s) {
            <span class="status">{{ status(s.status) }}</span>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (skladki(); as s) {
          @for (o of s.ostrzezenia; track o) {
            <p role="note">{{ ostrzezenie(o) }}</p>
          }
          <p>
            {{ wariant(s.wariant) }}, <ng-container i18n>dni ubezpieczenia:</ng-container>
            {{ s.dniUbezpieczenia }}
          </p>
          @if (meta(); as m) {
            <mkp-dostosuj-widok zasob="zus.skladki" (zapisano)="wczytajMetadane()" />
            <mkp-dynamic-form
              #formularz
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="s"
              [bledySerwera]="blad()"
              [tylkoPola]="true"
            />
            @if (edytowalne() && s.status !== 'Zatwierdzone') {
              <button mat-flat-button type="button" [disabled]="trwa()" (click)="zatwierdz()">
                @if (s.wersja > 0) {
                  <ng-container i18n>Zatwierdź korektę</ng-container>
                } @else {
                  <ng-container i18n>Zatwierdź składki</ng-container>
                }
              </button>
            }
          }
          @if (s.wersje.length > 0) {
            <h2 i18n>Historia zatwierdzeń</h2>
            <ul>
              @for (w of s.wersje; track w.wersja) {
                <li>
                  <ng-container i18n>Wersja</ng-container> {{ w.wersja }} —
                  {{ w.zatwierdzonoO | date: 'yyyy-MM-dd HH:mm' }};
                  <ng-container i18n>razem:</ng-container> {{ w.razem }} {{ w.uzasadnienie ?? '' }}
                </li>
              }
            </ul>
          }
        }
        <a mat-button routerLink="/zus/skladki" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .status {
      margin-left: 12px;
      font: var(--mat-sys-body-medium);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class ZusMiesiac {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly formularz = viewChild<DynamicForm>('formularz');

  protected readonly skladki = signal<SkladkiZus | null>(null);
  protected readonly meta = signal<MetadaneFormularzaZus | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly edytowalne = computed(
    () => this.meta()?.pola.some((p) => p.editable) ?? false,
  );
  private miesiac = '';

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.miesiac = p.get('miesiac') ?? '';
        void this.wczytaj();
      });
  }

  protected status(s: string): string {
    return etykietaStatusuZus(s);
  }

  protected wariant(w: string): string {
    return etykietaWariantuZus(w);
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezeniaZus(kod);
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(this.http.get<MetadaneFormularzaZus>(`${URL}/metadane-formularza`)),
      );
    } catch (e) {
      this.blad.set(this.problem(e));
    }
  }

  /** Wysyła też sumę widzianą na ekranie — serwer odmówi, gdy dane zmieniły się w międzyczasie. */
  protected async zatwierdz(): Promise<void> {
    const w = this.formularz()?.zbierz() as Record<string, unknown> | null | undefined;
    if (
      !w ||
      !(await this.potwierdzenie.zapytaj(
        $localize`Zatwierdzić składki? Późniejsza zmiana będzie możliwa tylko korektą z uzasadnieniem.`,
      ))
    ) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      this.skladki.set(
        await firstValueFrom(
          this.http.post<SkladkiZus>(`${URL}/${this.miesiac}/zatwierdz`, {
            uzasadnienie: w['uzasadnienie'] ?? null,
            razem: this.skladki()?.razem,
          }),
        ),
      );
      this.komunikat.set($localize`Składki zatwierdzone.`);
    } catch (e) {
      this.blad.set(this.problem(e));
    } finally {
      this.trwa.set(false);
    }
  }

  private async wczytaj(): Promise<void> {
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      this.skladki.set(await firstValueFrom(this.http.get<SkladkiZus>(`${URL}/${this.miesiac}`)));
      await this.wczytajMetadane();
    } catch (e) {
      this.blad.set(this.problem(e));
    }
  }

  private problem(e: unknown): BladZSerwera {
    return mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []);
  }
}
