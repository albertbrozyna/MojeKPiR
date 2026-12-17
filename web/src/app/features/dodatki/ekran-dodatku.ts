import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import { UkladModel } from '../../core/uklady/uklad-model';
import { DodatkiService, EkranDodatku } from '../../core/dodatki/dodatki.service';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

/**
 * Ogólna trasa ekranów dodatków (ADR-069): `/dodatki/:dodatek/:ekran[/:id]`. Ekran (lista albo formularz) pochodzi z rejestru
 * `GET /api/v1/dodatki/ekrany`, metadane i dane z endpointów dodatku — dodatek nie wymaga przebudowy SPA, a edytor układu
 * („Dostosuj widok”) działa, bo każdy ekran ma zasób układu `dodatek.{dodatek}.{ekran}`.
 */
@Component({
  selector: 'mkp-ekran-dodatku',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DynamicForm, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      @if (ekran(); as e) {
        <mat-card-header
          ><h1 mat-card-title>{{ e.tytul }}</h1></mat-card-header
        >
        <mat-card-content>
          @if (e.rodzaj === 'lista') {
            @if (formularz(); as f) {
              @if (f.mozeZapisywac) {
                <a mat-flat-button [routerLink]="f.sciezka" i18n>Nowy</a>
              }
            }
            <mkp-dostosuj-widok [zasob]="e.zasobUkladu" (zapisano)="odswiez.update((n) => n + 1)" />
            @for (n of [odswiez()]; track n) {
              <mkp-dynamic-list
                [metadaneUrl]="e.metadaneUrl"
                [daneUrl]="e.daneUrl"
                [kluczPreferencji]="e.zasobUkladu"
                [linkWiersza]="formularz()?.sciezka ?? null"
              />
            }
          } @else if (gotowy()) {
            <mkp-dostosuj-widok [zasob]="e.zasobUkladu" (zapisano)="zaladujFormularz()" />
            <mkp-dynamic-form
              [pola]="pola()"
              [uklad]="uklad()"
              [wartosci]="dane()"
              [bledySerwera]="blad()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
            @if (id() && e.mozeZapisywac) {
              <button mat-stroked-button type="button" (click)="usun()" i18n>Usuń</button>
            }
          }
          @if (blad() && !gotowy() && e.rodzaj === 'formularz') {
            <p class="blad" role="alert">{{ blad()?.komunikat }}</p>
          }
          @if (lista(); as l) {
            <a mat-button [routerLink]="l.sciezka" i18n>Wróć do listy</a>
          }
        </mat-card-content>
      } @else if (brak()) {
        <mat-card-content>
          <p role="alert" i18n>
            Ten ekran dodatku jest niedostępny — dodatek nie jest zainstalowany albo nie masz
            uprawnienia.
          </p>
        </mat-card-content>
      } @else if (blad()) {
        <mat-card-content>
          <p class="blad" role="alert">{{ blad()?.komunikat }}</p>
        </mat-card-content>
      }
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class EkranDodatkuStrona implements OnInit {
  private readonly dodatki = inject(DodatkiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly ekran = signal<EkranDodatku | null>(null);
  protected readonly formularz = signal<EkranDodatku | null>(null);
  protected readonly lista = signal<EkranDodatku | null>(null);
  protected readonly brak = signal(false);
  protected readonly id = signal<string | null>(null);
  protected readonly pola = signal<MetadanePola[]>([]);
  protected readonly uklad = signal<UkladModel | null>(null);
  protected readonly dane = signal<Record<string, unknown> | null>(null);
  protected readonly gotowy = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly odswiez = signal(0);

  private wszystkie: EkranDodatku[] | null = null;

  ngOnInit(): void {
    // Ten sam komponent obsługuje zmianę parametrów (np. po utworzeniu rekordu: /formularz → /formularz/:id).
    this.route.paramMap.subscribe(
      (p) => void this.pokaz(p.get('dodatek') ?? '', p.get('ekran') ?? '', p.get('id')),
    );
  }

  private async pokaz(dodatek: string, ekran: string, id: string | null): Promise<void> {
    this.blad.set(null);
    this.gotowy.set(false);
    this.id.set(id);
    try {
      this.wszystkie ??= await this.dodatki.ekrany();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
      return;
    }
    const znajdz = (nazwa: string | null) =>
      nazwa
        ? (this.wszystkie?.find((e) => e.dodatek === dodatek && e.ekran === nazwa) ?? null)
        : null;
    const e = znajdz(ekran);
    this.ekran.set(e);
    this.brak.set(e === null);
    this.formularz.set(e ? znajdz(e.ekranFormularza) : null);
    this.lista.set(e ? znajdz(e.ekranListy) : null);
    if (e?.rodzaj === 'formularz') {
      await this.zaladujFormularz();
    }
  }

  protected async zaladujFormularz(): Promise<void> {
    const e = this.ekran();
    if (!e) {
      return;
    }
    try {
      const meta = await this.dodatki.metadaneFormularza(e);
      const id = this.id();
      this.dane.set(id ? await this.dodatki.rekord(e, id) : {});
      this.pola.set(meta.pola);
      this.uklad.set(meta.uklad?.uklad ?? null);
      this.ekran.set({ ...e, mozeZapisywac: meta.ekran.mozeZapisywac });
      this.gotowy.set(true);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zapisz(wartosci: Record<string, unknown>): Promise<void> {
    const e = this.ekran();
    if (!e) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    // Odsyłamy też pola spoza formularza z odczytu (np. `wersja` — optymistyczna współbieżność po stronie dodatku).
    const dane = { ...(this.dane() ?? {}), ...wartosci };
    try {
      const id = this.id();
      if (id) {
        this.dane.set(await this.dodatki.zmien(e, id, dane));
      } else {
        const utworzony = await this.dodatki.utworz(e, dane);
        await this.router.navigate([e.sciezka, utworzony.id]);
      }
    } catch (err) {
      this.blad.set(
        mapujProblem(
          err,
          this.pola().map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }

  protected async usun(): Promise<void> {
    const e = this.ekran();
    const id = this.id();
    if (!e || !id || !(await this.potwierdzenie.zapytaj($localize`Usunąć rekord?`))) {
      return;
    }
    try {
      await this.dodatki.usun(e, id);
      await this.router.navigateByUrl(this.lista()?.sciezka ?? '/');
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
