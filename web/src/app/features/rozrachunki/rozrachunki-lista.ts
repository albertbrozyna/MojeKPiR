import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { Saldo, URL_ROZRACHUNKI } from './rozrachunki-modele';

/** Należności i zobowiązania (11a) z metadanych, układ `rozrachunki.lista`; nad listą salda wg walut. */
@Component({
  selector: 'mkp-rozrachunki-lista',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    KwotaPipe,
    DostosujWidok,
    DynamicList,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Rozrachunki</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <a mat-flat-button routerLink="/platnosci/nowa" i18n>Zarejestruj płatność</a>
          <a mat-stroked-button routerLink="/rozrachunki/nowy" i18n>Dodaj rozrachunek ręcznie</a>
          <a mat-button routerLink="/platnosci" i18n>Płatności</a>
          <a mat-button routerLink="/przelewy" i18n>Przelewy</a>
          <a mat-button routerLink="/windykacja" i18n>Noty i wezwania</a>
        </div>
        @for (s of salda(); track s.waluta) {
          <p>
            <ng-container i18n>Do otrzymania:</ng-container>&ngsp;
            <strong>{{ s.naleznosci | kwota: s.waluta }}</strong>
            (<ng-container i18n>po terminie</ng-container>
            {{ s.naleznosciPrzeterminowane | kwota: s.waluta }}),
            <ng-container i18n>do zapłaty:</ng-container>&ngsp;
            <strong>{{ s.zobowiazania | kwota: s.waluta }}</strong>
            (<ng-container i18n>po terminie</ng-container>
            {{ s.zobowiazaniaPrzeterminowane | kwota: s.waluta }})
          </p>
        }
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        <mkp-dostosuj-widok zasob="rozrachunki.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/rozrachunki/metadane-listy"
            daneUrl="/api/v1/rozrachunki"
            kluczPreferencji="rozrachunki"
            linkWiersza="/rozrachunki"
            [domyslneFiltry]="{ otwarte: true }"
          />
        }
        <details>
          <summary i18n>Uzupełnij rozrachunki starszych dokumentów</summary>
          <form class="pasek" (ngSubmit)="uzupelnij()">
            <mat-form-field appearance="outline">
              <mat-label i18n>Dokumenty od</mat-label>
              <input matInput type="date" name="od" [(ngModel)]="od" required />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Dokumenty do</mat-label>
              <input matInput type="date" name="do" [(ngModel)]="do" required />
            </mat-form-field>
            <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>Uzupełnij</button>
          </form>
        </details>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
      margin: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class RozrachunkiLista implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly salda = signal<Saldo[]>([]);
  protected readonly odswiez = signal(0);
  protected readonly trwa = signal(false);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected od = `${new Date().getFullYear()}-01-01`;
  protected do = `${new Date().getFullYear()}-12-31`;

  ngOnInit(): void {
    void this.wczytajSalda();
  }

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }

  protected async uzupelnij(): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      const w = await firstValueFrom(
        this.http.post<{ dodano: number; obcieto: boolean }>(`${URL_ROZRACHUNKI}/uzupelnij`, {
          od: this.od,
          do: this.do,
        }),
      );
      this.komunikat.set(
        w.obcieto
          ? $localize`Dopisano dokumentów: ${w.dodano}:liczba:. Zakres jest za duży — uruchom uzupełnienie ponownie.`
          : $localize`Dopisano dokumentów: ${w.dodano}:liczba:.`,
      );
      this.ponow();
      await this.wczytajSalda();
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }

  private async wczytajSalda(): Promise<void> {
    try {
      this.salda.set(await firstValueFrom(this.http.get<Saldo[]>(`${URL_ROZRACHUNKI}/salda`)));
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }
}
