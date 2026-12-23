import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { MetadaneFormularzaZus } from './zus-modele';

export type RodzajRejestruZus = 'platnosci' | 'ustawienia';

type Wiersz = Record<string, unknown> & { id: string };

/**
 * Lista z formularzem dodawania: wpłaty do ZUS albo oś czasu ustawień ZUS (rodzaj z danych trasy).
 * Z identyfikatorem w adresie pokazuje jeden wpis — wpłatę można tylko usunąć, ustawienie także zmienić.
 */
@Component({
  selector: 'mkp-zus-rejestr',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DynamicForm, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>{{ tytul }}</h1>
      </mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/zus/skladki" i18n>Składki ZUS</a>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (!id()) {
          <mkp-dostosuj-widok [zasob]="zasobListy" (zapisano)="odswiez.update((n) => n + 1)" />
          @for (n of [odswiez()]; track n) {
            <mkp-dynamic-list
              [metadaneUrl]="url + '/metadane-listy'"
              [daneUrl]="url"
              [kluczPreferencji]="'zus-' + rodzaj"
              [linkWiersza]="'/zus/' + rodzaj"
            />
          }
        }
        @if (widocznyFormularz()) {
          <h2>{{ id() ? szczegoly : nowy }}</h2>
          <mkp-dostosuj-widok [zasob]="zasobFormularza" (zapisano)="wczytajMetadane()" />
          <mkp-dynamic-form
            [pola]="pola()"
            [uklad]="meta()?.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            [tylkoPola]="!moznaZapisac()"
            (zapisz)="zapisz($event)"
          />
        }
        @if (id()) {
          @if (edytowalne() && wpis()) {
            <button mat-stroked-button type="button" [disabled]="trwa()" (click)="usun()" i18n>
              Usuń
            </button>
          }
          <a mat-button [routerLink]="'/zus/' + rodzaj" i18n>Wróć do listy</a>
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
export class ZusRejestr {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly route = inject(ActivatedRoute);

  protected readonly rodzaj = this.route.snapshot.data['rodzaj'] as RodzajRejestruZus;
  protected readonly url = `/api/v1/zus/${this.rodzaj}`;
  protected readonly zasobListy = `zus.${this.rodzaj}.lista`;
  protected readonly zasobFormularza =
    this.rodzaj === 'platnosci' ? 'zus.platnosc' : 'zus.ustawienia';
  protected readonly tytul =
    this.rodzaj === 'platnosci' ? $localize`Wpłaty do ZUS` : $localize`Ustawienia ZUS`;
  protected readonly nowy =
    this.rodzaj === 'platnosci' ? $localize`Nowa wpłata` : $localize`Ustawienia od miesiąca`;
  protected readonly szczegoly = $localize`Szczegóły`;

  protected readonly odswiez = signal(0);
  protected readonly id = signal<string | null>(null);
  protected readonly wpis = signal<Wiersz | null>(null);
  protected readonly meta = signal<MetadaneFormularzaZus | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  private readonly wzorzec = signal<Record<string, unknown>>({});
  private klucz = crypto.randomUUID();

  protected readonly edytowalne = computed(
    () => this.meta()?.pola.some((p) => p.editable) ?? false,
  );
  protected readonly moznaZapisac = computed(
    () => this.edytowalne() && (!this.id() || this.rodzaj === 'ustawienia'),
  );
  protected readonly widocznyFormularz = computed(
    () => this.meta() !== null && (this.id() ? this.wpis() !== null : this.edytowalne()),
  );
  protected readonly wartosci = computed(() => (this.id() ? this.wpis() : this.wzorzec()));
  /** Istniejącej wpłaty się nie zmienia, a data ustawienia wskazuje, który wpis jest poprawiany. */
  protected readonly pola = computed(() =>
    (this.meta()?.pola ?? []).map((p) =>
      this.id() && (this.rodzaj === 'platnosci' || p.name === 'obowiazujeOd')
        ? { ...p, editable: false }
        : p,
    ),
  );

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((p) => {
      this.id.set(p.get('id'));
      void this.wczytaj();
    });
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(
          this.http.get<MetadaneFormularzaZus>(`${this.url}/metadane-formularza`),
        ),
      );
    } catch (e) {
      this.blad.set(this.problem(e));
    }
  }

  protected async zapisz(wartosci: Record<string, unknown>): Promise<void> {
    const dane = this.wpis()
      ? { ...wartosci, obowiazujeOd: this.wpis()?.['obowiazujeOd'] }
      : wartosci;
    await this.wyslij(async () => {
      // Ten sam klucz przy ponowieniu po błędzie sieci nie zapisze wpłaty dwa razy.
      await firstValueFrom(
        this.http.post(this.url, dane, { headers: { 'Idempotency-Key': this.klucz } }),
      );
      this.klucz = crypto.randomUUID();
      this.wzorzec.set({});
      this.odswiez.update((n) => n + 1);
      this.komunikat.set($localize`Zapisano.`);
    });
  }

  protected async usun(): Promise<void> {
    if (!(await this.potwierdzenie.zapytaj($localize`Usunąć ten wpis?`))) {
      return;
    }
    await this.wyslij(async () => {
      await firstValueFrom(this.http.delete(`${this.url}/${this.id()}`));
      await this.router.navigateByUrl(`/zus/${this.rodzaj}`);
    });
  }

  private async wyslij(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (e) {
      this.blad.set(this.problem(e));
    } finally {
      this.trwa.set(false);
    }
  }

  private async wczytaj(): Promise<void> {
    this.blad.set(null);
    this.wpis.set(null);
    await this.wczytajMetadane();
    const id = this.id();
    if (!id) {
      return;
    }
    try {
      const lista = await firstValueFrom(this.http.get<{ items: Wiersz[] }>(this.url));
      this.wpis.set(lista.items.find((w) => w.id === id) ?? null);
      if (!this.wpis()) {
        this.komunikat.set($localize`Ten wpis już nie istnieje.`);
      }
    } catch (e) {
      this.blad.set(this.problem(e));
    }
  }

  private problem(e: unknown): BladZSerwera {
    return mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []);
  }
}
