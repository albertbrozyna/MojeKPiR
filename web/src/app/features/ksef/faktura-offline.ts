import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, MetadaneListy, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import type { FakturaOfflineKsef } from './ksef-model';

const URL = '/api/v1/ksef/offline';

const NAZWY_PLIKOW: Readonly<Record<string, string>> = {
  xml: 'faktura.xml',
  wizualizacja: 'faktura.pdf',
};

/** Faktura wystawiona offline: termin i stan przesłania, kody QR, korekta techniczna; operacje z `_actions`. */
@Component({
  selector: 'mkp-faktura-offline',
  imports: [RouterLink, MatButtonModule, MatCardModule, DataPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktura offline</h1></mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (faktura(); as f) {
          <dl aria-live="polite">
            <dt i18n>Faktura</dt>
            <dd>
              <a [routerLink]="['/faktury', f.fakturaId]">{{ f.numerFaktury }}</a>
              <ng-container i18n>z dnia {{ f.dataWystawienia | data }}</ng-container>
            </dd>
            <dt i18n>Środowisko</dt>
            <dd>{{ etykieta('srodowisko', f.srodowisko) }}</dd>
            <dt i18n>Tryb</dt>
            <dd>{{ etykieta('tryb', f.tryb) }} — {{ f.uzasadnienie }}</dd>
            <dt i18n>Stan</dt>
            <dd>
              <span class="znaczek">{{ etykieta('status', f.status) }}</span>
              <a [routerLink]="['/ksef/wysylki', f.wysylkaId]" i18n>Przebieg wysyłki</a>
            </dd>
            <dt i18n>Termin przesłania</dt>
            <dd [class.blad]="f.poTerminie">
              @if (f.termin) {
                {{ f.termin | data }}
              } @else {
                <ng-container i18n>liczy się od końca zdarzenia</ng-container>
              }
              @if (f.poTerminie) {
                <ng-container i18n>(po terminie)</ng-container>
              }
            </dd>
            @if (f.numerKsef) {
              <dt i18n>Numer KSeF</dt>
              <dd>{{ f.numerKsef }}</dd>
            }
            @if (f.blad) {
              <dt i18n>Błąd</dt>
              <dd class="blad">
                {{ f.blad }}
                @if (f.kodBledu) {
                  ({{ f.kodBledu }})
                }
              </dd>
            }
            <dt i18n>KOD I (OFFLINE)</dt>
            <dd>{{ f.adresFaktury }}</dd>
            <dt i18n>KOD II (CERTYFIKAT)</dt>
            <dd>{{ f.adresCertyfikatu }}</dd>
          </dl>
          @if (f.status === 'Zwolniona') {
            <p role="note" i18n>
              Podczas awarii całkowitej tej faktury nie przesyła się do KSeF. Program jej nie wyśle.
            </p>
          } @else if (!f.numerKsef) {
            <p role="note" i18n>
              Program prześle tę fakturę sam. Do nadania numeru KSeF wydruk ma dwa kody QR.
            </p>
          }
          <div class="pasek">
            @for (a of akcje(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.title]="a.disabledReason"
                (click)="wykonaj(a)"
              >
                {{ a.label }}
              </button>
            }
            <button mat-button type="button" [disabled]="trwa()" (click)="wczytaj()" i18n>
              Odśwież
            </button>
            <a mat-button routerLink="/ksef/offline" i18n>Wróć do listy</a>
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    dl {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
    }
    dd {
      margin: 0;
      overflow-wrap: anywhere;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class FakturaOfflineKarta implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly pliki = inject(PlikiZSerwera);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly faktura = signal<FakturaOfflineKsef | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  private readonly meta = signal<MetadaneListy | null>(null);

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected etykieta(kolumna: string, wartosc: string): string {
    const opcje = this.meta()?.columns.find((c) => c.name === kolumna)?.options;
    return opcje?.find((o) => o.value === wartosc)?.label ?? wartosc;
  }

  protected wczytaj(): Promise<void> {
    return this.obsluz(() => this.pobierz());
  }

  protected async wykonaj(a: AkcjaZasobu): Promise<void> {
    if (a.method === 'GET') {
      await this.obsluz(() => this.pliki.pobierz(a.href, NAZWY_PLIKOW[a.id] ?? 'plik'));
    } else if (!a.confirm || (await this.potwierdzenie.zapytaj(a.confirm))) {
      await this.obsluz(async () => {
        await firstValueFrom(this.http.request(a.method, a.href));
        await this.pobierz();
      });
    }
  }

  private async pobierz(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    if (!this.meta()) {
      this.meta.set(await firstValueFrom(this.http.get<MetadaneListy>(`${URL}/metadane-listy`)));
    }
    const odp = await firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<FakturaOfflineKsef>>(`${URL}/${id}`),
    );
    this.faktura.set(odp.data);
    this.akcje.set(odp._actions);
  }

  private async obsluz(f: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await f();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}
