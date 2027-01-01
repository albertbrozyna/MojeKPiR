import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Ewidencja sprzedaży i zakupu VAT (08a) z metadanych, układ `vat.ewidencja.lista`; uzupełnienie dopisuje pominięte dokumenty. */
@Component({
  selector: 'mkp-vat-ewidencja',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DynamicList,
    DostosujWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Ewidencja VAT</h1></mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/vat/rozliczenia" i18n>Rozliczenia VAT</a>
        <a mat-button routerLink="/vat/oznaczenia" i18n>Oznacz wiele zapisów</a>
        <form class="pasek" (ngSubmit)="uzupelnij()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Dokumenty od</mat-label>
            <input matInput type="date" name="od" [(ngModel)]="od" required />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Dokumenty do</mat-label>
            <input matInput type="date" name="do" [(ngModel)]="do" required />
          </mat-form-field>
          <button mat-stroked-button type="submit" [disabled]="trwa()" i18n>
            Uzupełnij ewidencję
          </button>
        </form>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of bledyPol(b); track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        <mkp-dostosuj-widok zasob="vat.ewidencja.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/vat/zapisy/metadane-listy"
            daneUrl="/api/v1/vat/zapisy"
            kluczPreferencji="vat-ewidencja"
            linkWiersza="/vat/ewidencja"
          />
        }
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
export class VatEwidencja {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly trwa = signal(false);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected od = `${new Date().getFullYear()}-01-01`;
  protected do = `${new Date().getFullYear()}-12-31`;

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }

  protected bledyPol(b: BladZSerwera): string[] {
    return [...Object.values(b.bledyPol).flat(), ...b.bledyOgolne];
  }

  protected async uzupelnij(): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      const w = await firstValueFrom(
        this.http.post<{ dodano: number; obcieto: boolean }>('/api/v1/vat/zapisy/uzupelnij', {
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
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
