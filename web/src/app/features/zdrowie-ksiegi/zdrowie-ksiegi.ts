import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink, UrlTree } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Subscription } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';

export interface UstalenieZdrowia {
  poziom: 'Blad' | 'Ostrzezenie';
  tekst: string;
  data: string | null;
  link: string | null;
}

export interface KontrolaZdrowia {
  kod: string;
  tytul: string;
  opis: string;
  stan: 'Ok' | 'Ostrzezenia' | 'Bledy' | 'Niesprawdzona' | 'Niedostepna';
  uwaga: string | null;
  bledy: number;
  ostrzezenia: number;
  ustalenia: UstalenieZdrowia[];
}

export interface ZdrowieKsiegi {
  okres: string;
  od: string;
  do: string;
  stan: string;
  pelne: boolean;
  bledy: number;
  ostrzezenia: number;
  kontrole: KontrolaZdrowia[];
}

/** Zdrowie księgi (etap 20, ADR-109): wyniki kontroli spójności za miesiąc, kwartał albo rok; okres w adresie, więc link z powiadomienia prowadzi prosto do niego. */
@Component({
  selector: 'mkp-zdrowie-ksiegi',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Zdrowie księgi</h1></mat-card-header>
      <mat-card-content>
        <form class="pasek" [formGroup]="formularz" (ngSubmit)="pokaz()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Okres</mat-label>
            <input matInput formControlName="okres" maxlength="7" autocomplete="off" />
            <mat-hint i18n>Np. 2026-11, 2026-Q4 albo 2026</mat-hint>
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Sprawdź</button>
        </form>
        @if (trwa()) {
          <p role="status" i18n>Sprawdzam…</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.bledyOgolne.join(' ') || b.komunikat }}</p>
        }
        @if (dane(); as d) {
          <p class="stan" role="status">
            @if (d.bledy + d.ostrzezenia > 0) {
              <ng-container i18n
                >{{ d.okres }}: błędy {{ d.bledy }}, ostrzeżenia {{ d.ostrzezenia }}.</ng-container
              >
            } @else if (d.pelne) {
              <ng-container i18n>{{ d.okres }}: wszystko się zgadza.</ng-container>
            } @else {
              <ng-container i18n>{{ d.okres }}: brak spraw w wykonanych kontrolach.</ng-container>
            }
            @if (!d.pelne) {
              <ng-container i18n>Części kontroli nie wykonano w całości.</ng-container>
            }
          </p>
          @for (k of d.kontrole; track k.kod) {
            <section [attr.aria-labelledby]="'kontrola-' + k.kod">
              <h2 [id]="'kontrola-' + k.kod">{{ k.tytul }} — {{ stan(k.stan) }}</h2>
              <p>{{ k.opis }}</p>
              @if (k.uwaga) {
                <p role="note">{{ k.uwaga }}</p>
              }
              @if (k.ustalenia.length > 0) {
                <ul>
                  @for (u of k.ustalenia; track $index) {
                    <li>
                      <strong [class.blad]="u.poziom === 'Blad'">{{ poziom(u.poziom) }}:</strong>
                      @if (u.data) {
                        {{ u.data }},
                      }
                      @if (u.link) {
                        <a [routerLink]="adres(u.link)">{{ u.tekst }}</a>
                      } @else {
                        {{ u.tekst }}
                      }
                    </li>
                  }
                </ul>
                @if (k.bledy + k.ostrzezenia > k.ustalenia.length) {
                  <p i18n>
                    Pokazano {{ k.ustalenia.length }} z {{ k.bledy + k.ostrzezenia }}. Wszystkie są
                    w raporcie.
                  </p>
                }
              }
            </section>
          }
          <p><a routerLink="/raporty" i18n>Pobierz lub wydrukuj raport „Zdrowie księgi”</a></p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      gap: 8px;
      margin: 8px 0;
    }
    .stan {
      font-weight: 500;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class ZdrowieKsiegiEkran {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private zapytanie?: Subscription;
  private zAdresu = '';

  protected readonly okres = new FormControl('', { nonNullable: true });
  protected readonly formularz = new FormGroup({ okres: this.okres });
  protected readonly dane = signal<ZdrowieKsiegi | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);

  constructor() {
    inject(ActivatedRoute)
      .queryParamMap.pipe(takeUntilDestroyed())
      .subscribe((p) => this.wczytaj(p.get('okres') ?? ''));
    inject(DestroyRef).onDestroy(() => this.zapytanie?.unsubscribe());
  }

  protected stan(s: KontrolaZdrowia['stan']): string {
    switch (s) {
      case 'Ok':
        return $localize`w porządku`;
      case 'Ostrzezenia':
        return $localize`do sprawdzenia`;
      case 'Bledy':
        return $localize`do poprawy`;
      case 'Niedostepna':
        return $localize`brak uprawnienia`;
      default:
        return $localize`nie sprawdzono`;
    }
  }

  protected poziom(p: UstalenieZdrowia['poziom']): string {
    return p === 'Blad' ? $localize`Błąd` : $localize`Ostrzeżenie`;
  }

  /** Link z serwera to gotowy adres (bywa z parametrami i zakodowanym id), więc nie wolno go kodować drugi raz. */
  protected adres(link: string): UrlTree {
    return this.router.parseUrl(link);
  }

  /** Ten sam okres nie zmienia adresu, więc sprawdzenie ponawia się bezpośrednio. */
  protected pokaz(): void {
    const okres = this.okres.value.trim();
    if (okres === this.zAdresu) {
      this.wczytaj(okres);
    } else {
      void this.router.navigate(['/zdrowie-ksiegi'], { queryParams: okres ? { okres } : {} });
    }
  }

  private wczytaj(okres: string): void {
    this.zAdresu = okres;
    this.okres.setValue(okres);
    this.zapytanie?.unsubscribe();
    this.trwa.set(true);
    this.blad.set(null);
    this.dane.set(null);
    const params: Record<string, string> = okres ? { okres } : {};
    this.zapytanie = this.http.get<ZdrowieKsiegi>('/api/v1/zdrowie-ksiegi', { params }).subscribe({
      next: (d) => {
        this.dane.set(d);
        this.okres.setValue(d.okres);
        this.trwa.set(false);
      },
      error: (err: unknown) => {
        this.blad.set(mapujProblem(err, []));
        this.trwa.set(false);
      },
    });
  }
}
