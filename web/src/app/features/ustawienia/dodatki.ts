import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DodatkiInstancji, DodatkiService } from '../../core/dodatki/dodatki.service';

/**
 * Dodatki instancji (ADR-069): stan załadowania, powód pominięcia, wersja kontraktu, uprawnienia, SHA-256 i ekrany — tylko dla administratora
 * instancji. Instalacja świadomie poza UI: katalog w `plugins/` + wpis w `Plugins:Allowed` + restart (dodatek to zaufany kod w procesie).
 */
@Component({
  selector: 'mkp-dodatki',
  imports: [MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Dodatki</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Instalacja dodatku: skopiuj jego katalog (z plikiem plugin.json) do katalogu plugins/
          serwera, dopisz identyfikator do listy Plugins:Allowed i uruchom ponownie aplikację.
          Usunięcie: usuń wpis z listy i uruchom ponownie.
        </p>
        @if (stan(); as s) {
          <p>
            <ng-container i18n>Wersja kontraktu rozszerzeń:</ng-container>
            <strong>{{ s.wersjaKontraktu }}</strong>
          </p>
          @if (s.dodatki.length === 0) {
            <p i18n>Brak dodatków w katalogu plugins/.</p>
          } @else {
            <table>
              <caption class="ukryty" i18n>
                Dodatki w katalogu plugins/
              </caption>
              <thead>
                <tr>
                  <th scope="col" i18n>Dodatek</th>
                  <th scope="col" i18n>Wersja</th>
                  <th scope="col" i18n>Kontrakt</th>
                  <th scope="col" i18n>Stan</th>
                  <th scope="col" i18n>Uprawnienia</th>
                  <th scope="col" i18n>Ekrany</th>
                  <th scope="col">SHA-256</th>
                </tr>
              </thead>
              <tbody>
                @for (d of s.dodatki; track d.katalog) {
                  <tr>
                    <td>
                      <strong>{{ d.nazwa ?? d.katalog }}</strong><br /><code>{{
                        d.id ?? '—'
                      }}</code>
                    </td>
                    <td>{{ d.wersja ?? '—' }}</td>
                    <td>
                      {{ d.kontraktMin ?? '—' }}{{ d.kontraktMax ? '–' + d.kontraktMax : '+' }}
                    </td>
                    <td>
                      @if (d.zaladowany) {
                        <span i18n>Załadowany</span>
                      } @else {
                        <span class="blad"
                          ><ng-container i18n>Pominięty:</ng-container>
                          {{ d.powodPominiecia }}</span
                        >
                      }
                    </td>
                    <td>{{ d.uprawnienia.join(', ') }}</td>
                    <td>
                      @for (e of d.ekrany; track e.ekran) {
                        <div>{{ e.tytul }} ({{ e.rodzaj }}, {{ e.uprawnienie }})</div>
                      }
                    </td>
                    <td>
                      <code [attr.title]="d.sha256">{{
                        d.sha256 ? d.sha256.slice(0, 12) + '…' : '—'
                      }}</code>
                      @if (d.sha256WManifescie) {
                        <span i18n>(zweryfikowany)</span>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }
          @if (s.odrzuconeEkrany.length > 0) {
            <h2 i18n>Odrzucone deklaracje ekranów</h2>
            <ul>
              @for (o of s.odrzuconeEkrany; track $index) {
                <li>
                  <code>{{ o.dodatek }}{{ o.ekran ? '/' + o.ekran : '' }}</code
                  >: {{ o.powod }}
                </li>
              }
            </ul>
          }
        } @else if (blad(); as b) {
          <p class="blad" role="alert">
            @if (b.status === 403) {
              <ng-container i18n
                >Ten ekran jest dostępny tylko dla administratora instancji.</ng-container
              >
            } @else {
              {{ b.komunikat }}
            }
          </p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    table {
      border-collapse: collapse;
      width: 100%;
    }
    th,
    td {
      text-align: start;
      vertical-align: top;
      padding: 4px 8px;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .ukryty {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class Dodatki implements OnInit {
  private readonly dodatki = inject(DodatkiService);

  protected readonly stan = signal<DodatkiInstancji | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);

  async ngOnInit(): Promise<void> {
    try {
      this.stan.set(await this.dodatki.dodatkiInstancji());
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }
}
