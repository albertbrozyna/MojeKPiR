import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { JpkService, MetadaneGenerowaniaJpk, WynikGenerowania } from '../../core/kpir/jpk.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Domyślnie złożenie za poprzedni miesiąc. */
export function wartosciJpkV7(dzis: Date): Record<string, unknown> {
  const m = new Date(dzis.getFullYear(), dzis.getMonth() - 1, 1);
  return {
    miesiac: `${m.getFullYear()}-${String(m.getMonth() + 1).padStart(2, '0')}`,
    celZlozenia: '1',
  };
}

/** Zakres pliku ma znaczenie tylko w korekcie — przy złożeniu ukryte pole nie może trafić do zlecenia. */
export function zlecenieJpkV7(payload: Record<string, unknown>): Record<string, unknown> {
  return String(payload['celZlozenia']) === '1' ? { ...payload, czesc: null } : payload;
}

/** JPK_V7M/JPK_V7K: formularz z metadanych (układ `vat.jpk.generowanie`) i lista plików; operacje na pliku — na wspólnym ekranie pliku JPK. */
@Component({
  selector: 'mkp-vat-jpk',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>JPK_V7</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Plik powstaje z zatwierdzonego rozliczenia VAT. Przy rozliczeniu kwartalnym deklaracja
          jest w pliku za ostatni miesiąc kwartału, a wcześniejsze miesiące to sama ewidencja.
        </p>
        @if (wynik(); as w) {
          <p role="status">
            <ng-container i18n>Plik JPK wygenerowany i zapisany w archiwum.</ng-container>
            <a [routerLink]="['/kpir/jpk', w.plik.id]" i18n>Otwórz plik</a>
          </p>
          @if (w.ostrzezenia.length > 0) {
            <ul>
              @for (o of w.ostrzezenia; track o) {
                <li>{{ o }}</li>
              }
            </ul>
          }
        }
        @if (meta(); as m) {
          @if (!m.danePodatnikaZProfilu) {
            <p>
              <ng-container i18n>Dane podatnika można zapisać raz w profilu firmy.</ng-container>
              <a routerLink="/firma" i18n>Przejdź do danych firmy</a>
            </p>
          }
          <mkp-dostosuj-widok zasob="vat.jpk.generowanie" (zapisano)="wczytaj()" />
          <mkp-dynamic-form
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            etykieta="Generuj"
            i18n-etykieta
            (zapisz)="generuj($event)"
          />
        } @else if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        <h2 i18n>Pliki</h2>
        <!-- Zmiana licznika odtwarza listę po wygenerowaniu pliku. -->
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kpir/jpk/metadane-listy"
            daneUrl="/api/v1/kpir/jpk"
            kluczPreferencji="kpir-jpk"
            linkWiersza="/kpir/jpk"
          />
        }
        <a mat-button routerLink="/vat/rozliczenia" i18n>Rozliczenia VAT</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class VatJpk implements OnInit {
  private readonly api = inject(JpkService);

  protected readonly wartosci = wartosciJpkV7(new Date());
  protected readonly meta = signal<MetadaneGenerowaniaJpk | null>(null);
  protected readonly wynik = signal<WynikGenerowania | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly odswiez = signal(0);

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected async wczytaj(): Promise<void> {
    try {
      this.meta.set(await this.api.metadaneGenerowaniaV7());
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected async generuj(payload: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.wynik.set(null);
    try {
      this.wynik.set(await this.api.generujV7(zlecenieJpkV7(payload)));
      this.odswiez.update((n) => n + 1);
    } catch (e) {
      this.blad.set(
        mapujProblem(
          e,
          (this.meta()?.pola ?? []).map((p) => p.name),
        ),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}
