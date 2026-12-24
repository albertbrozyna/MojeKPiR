import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { problemZBledu } from '../../core/auth/problem';
import { AgentKrok, AgentService, AgentStatus, SesjaAgenta } from '../../core/agent/agent.service';

/** Czytelna etykieta statusu kroku/sesji (kody z serwera). */
export function etykietaStatusu(status: string): string {
  const mapa: Record<string, string> = {
    Rozmowa: $localize`Rozmowa`,
    PlanGotowy: $localize`Plan czeka na zatwierdzenie`,
    Zatwierdzona: $localize`Zatwierdzona`,
    Wykonywanie: $localize`Wykonywanie…`,
    OczekujePotwierdzenia: $localize`Zmiany czekają na potwierdzenie`,
    Potwierdzona: $localize`Potwierdzona`,
    Cofanie: $localize`Cofanie…`,
    Odrzucona: $localize`Odrzucona`,
    Anulowana: $localize`Anulowana`,
  };
  return mapa[status] ?? status;
}

/**
 * Panel agenta AI (ADR-058): rozmowa, karta planu z zaznaczaniem i edycją kroków, postęp, podsumowanie z Potwierdź/Odrzuć.
 * Agent niczego nie zatwierdza — wszystkie decyzje są tu, w uwierzytelnionych wywołaniach użytkownika.
 */
@Component({
  selector: 'mkp-agent',
  imports: [
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Agent AI</h1></mat-card-header>
      <mat-card-content>
        @if (status() === null) {
          <p role="status" i18n>Ładowanie…</p>
        } @else if (!status()!.wlaczony) {
          <p role="status" data-testid="agent-wylaczony" i18n>
            Agent wyłączony. Administrator może go włączyć w konfiguracji serwera (Agent:Enabled).
          </p>
        } @else {
          @if (status()!.daneOpuszczajaSerwer) {
            <p class="ostrzezenie" data-testid="agent-prywatnosc" i18n>
              Uwaga: rozmowa i wyniki narzędzi są wysyłane do zewnętrznego dostawcy modelu.
            </p>
          }
          @if (blad()) {
            <p class="blad" role="alert" data-testid="agent-blad">{{ blad() }}</p>
          }
          @if (sesja(); as s) {
            <p data-testid="agent-status" aria-live="polite">{{ etykieta(s.status) }}</p>
            <ol class="rozmowa" aria-label="Rozmowa" i18n-aria-label>
              @for (w of s.wiadomosci; track $index) {
                <li [class]="w.rola" data-testid="wiadomosc">
                  <strong>{{ w.rola === 'user' ? 'Ty' : 'Agent' }}:</strong> {{ w.tekst }}
                </li>
              }
            </ol>

            @if (s.plan; as plan) {
              <section aria-labelledby="plan-naglowek" data-testid="plan">
                <h3 id="plan-naglowek" i18n>Plan</h3>
                <p>{{ plan.podsumowanie }}</p>
                <ol>
                  @for (k of plan.kroki; track k.n) {
                    <li data-testid="krok">
                      @if (planDoZatwierdzenia(s)) {
                        <mat-checkbox
                          [checked]="zaznaczone().has(k.n)"
                          [disabled]="k.reczny"
                          (change)="przelacz(k.n)"
                          [aria-label]="'Zatwierdź krok ' + k.n"
                        >
                          <strong>{{ k.opis }}</strong>
                        </mat-checkbox>
                      } @else {
                        <strong>{{ k.opis }}</strong>
                      }
                      <div>
                        @if (k.narzedzie) {
                          <code>{{ k.narzedzie }}</code>
                        }
                        — {{ k.efekt }}
                      </div>
                      @if (k.reczny) {
                        <div data-testid="krok-reczny" class="ostrzezenie" i18n>
                          Wykonaj ręcznie: {{ k.powodReczny }}
                        </div>
                      }
                      @if (k.argumenty) {
                        <pre>{{ pokaz(k.argumenty) }}</pre>
                      }
                      @if (planDoZatwierdzenia(s) && k.argumenty && !k.reczny) {
                        <button mat-button type="button" (click)="edytuj(k)" i18n>Edytuj</button>
                      }
                      <span data-testid="krok-status">{{ k.status }}</span>
                      @if (k.blad) {
                        <span class="blad">{{ k.blad }}</span>
                      }
                    </li>
                  }
                </ol>
                @if (edytowany(); as e) {
                  <div class="edycja">
                    <mat-form-field>
                      <mat-label i18n>Argumenty kroku {{ e.n }} (JSON)</mat-label>
                      <textarea matInput rows="6" name="args" [(ngModel)]="edycjaTekst"></textarea>
                    </mat-form-field>
                    <button mat-flat-button type="button" (click)="zapiszEdycje()" i18n>
                      Zapisz krok
                    </button>
                    <button mat-button type="button" (click)="edytowany.set(null)" i18n>
                      Anuluj edycję
                    </button>
                  </div>
                }
                @if (planDoZatwierdzenia(s)) {
                  <button
                    mat-flat-button
                    type="button"
                    data-testid="zatwierdz"
                    [disabled]="zaznaczone().size === 0 || pracuje()"
                    (click)="zatwierdz(s)"
                    i18n
                  >
                    Zatwierdź zaznaczone kroki
                  </button>
                  <button mat-button type="button" (click)="anuluj(s)" i18n>Anuluj</button>
                }
                @if (s.status === 'Zatwierdzona') {
                  <button
                    mat-flat-button
                    type="button"
                    data-testid="wykonaj"
                    [disabled]="pracuje()"
                    (click)="wykonaj(s)"
                    i18n
                  >
                    Wykonaj zatwierdzone
                  </button>
                }
                @if (s.status === 'OczekujePotwierdzenia') {
                  <p data-testid="podsumowanie" i18n>
                    Zrobiłem powyższe kroki. Zmiany są zapisane, ale czekają na Twoje potwierdzenie.
                    Potwierdzasz?
                  </p>
                  <button
                    mat-flat-button
                    type="button"
                    data-testid="potwierdz"
                    [disabled]="pracuje()"
                    (click)="potwierdz(s)"
                    i18n
                  >
                    Potwierdź
                  </button>
                  <button
                    mat-button
                    type="button"
                    data-testid="odrzuc"
                    [disabled]="pracuje()"
                    (click)="odrzuc(s)"
                    i18n
                  >
                    Odrzuć i cofnij
                  </button>
                }
                @if (plan.raportCofniecia) {
                  <pre data-testid="raport-cofniecia">{{ plan.raportCofniecia }}</pre>
                }
              </section>
            }
          }
          @if (!sesja() || mozeRozmawiac()) {
            <form (ngSubmit)="wyslij()" class="wiadomosc">
              <mat-form-field>
                <mat-label i18n>Polecenie dla agenta</mat-label>
                <textarea
                  matInput
                  rows="3"
                  name="tekst"
                  [(ngModel)]="tekst"
                  [attr.maxlength]="status()!.maksZnakowWiadomosci"
                ></textarea>
              </mat-form-field>
              <button mat-flat-button type="submit" [disabled]="!tekst.trim() || pracuje()" i18n>
                Wyślij
              </button>
            </form>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .ostrzezenie {
      color: var(--mat-sys-tertiary);
    }
    .rozmowa {
      list-style: none;
      padding: 0;
    }
    .wiadomosc {
      display: flex;
      flex-direction: column;
      gap: 8px;
      max-width: 640px;
    }
    pre {
      white-space: pre-wrap;
      word-break: break-word;
    }
  `,
})
export class AgentStrona implements OnInit {
  private readonly agent = inject(AgentService);

  readonly status = signal<AgentStatus | null>(null);
  readonly sesja = signal<SesjaAgenta | null>(null);
  readonly zaznaczone = signal<ReadonlySet<number>>(new Set());
  readonly edytowany = signal<AgentKrok | null>(null);
  readonly pracuje = signal(false);
  readonly blad = signal('');
  tekst = '';
  edycjaTekst = '';

  readonly etykieta = etykietaStatusu;

  async ngOnInit(): Promise<void> {
    try {
      this.status.set(await this.agent.status());
    } catch (e) {
      this.status.set({
        wlaczony: false,
        dostawca: null,
        model: null,
        daneOpuszczajaSerwer: false,
        maksKrokowPlanu: 0,
        maksZnakowWiadomosci: 4000,
      });
      this.blad.set(this.opisBledu(e));
    }
  }

  mozeRozmawiac(): boolean {
    const s = this.sesja()?.status;
    return s === 'Rozmowa' || s === 'PlanGotowy';
  }

  planDoZatwierdzenia(s: SesjaAgenta): boolean {
    return s.status === 'PlanGotowy' && s.plan !== null;
  }

  pokaz(argumenty: Record<string, unknown>): string {
    return JSON.stringify(argumenty, null, 2);
  }

  przelacz(n: number): void {
    const kopia = new Set(this.zaznaczone());
    if (kopia.has(n)) {
      kopia.delete(n);
    } else {
      kopia.add(n);
    }
    this.zaznaczone.set(kopia);
  }

  edytuj(k: AgentKrok): void {
    this.edytowany.set(k);
    this.edycjaTekst = JSON.stringify(k.argumenty ?? {}, null, 2);
  }

  wyslij = () =>
    this.dzialaj(async () => {
      const tresc = this.tekst.trim();
      const biezaca = this.sesja() ?? (await this.agent.utworz());
      this.tekst = '';
      this.ustaw(await this.agent.wyslij(biezaca.id, tresc));
    });

  zapiszEdycje = () =>
    this.dzialaj(async () => {
      const s = this.sesja();
      const k = this.edytowany();
      if (!s?.plan || !k) {
        return;
      }
      let argumenty: unknown;
      try {
        argumenty = JSON.parse(this.edycjaTekst);
      } catch {
        this.blad.set($localize`Argumenty muszą być poprawnym JSON.`);
        return;
      }
      if (typeof argumenty !== 'object' || argumenty === null || Array.isArray(argumenty)) {
        this.blad.set($localize`Argumenty muszą być obiektem JSON.`);
        return;
      }
      this.ustaw(
        await this.agent.edytujKrok(s.id, s.plan.hash, k.n, argumenty as Record<string, unknown>),
      );
      this.edytowany.set(null);
    });

  zatwierdz = (s: SesjaAgenta) =>
    this.dzialaj(async () => {
      if (!s.plan) {
        return;
      }
      const kroki = [...this.zaznaczone()].sort((a, b) => a - b);
      this.ustaw(await this.agent.zatwierdz(s.id, s.plan.hash, kroki));
    });

  wykonaj = (s: SesjaAgenta) =>
    this.dzialaj(async () => this.ustaw(await this.agent.wykonaj(s.id)));

  potwierdz = (s: SesjaAgenta) =>
    this.dzialaj(async () => this.ustaw(await this.agent.potwierdz(s.id)));

  odrzuc = (s: SesjaAgenta) => this.dzialaj(async () => this.ustaw(await this.agent.odrzuc(s.id)));

  anuluj = (s: SesjaAgenta) => this.dzialaj(async () => this.ustaw(await this.agent.anuluj(s.id)));

  private ustaw(s: SesjaAgenta): void {
    this.sesja.set(s);
    // Domyślnie zaznaczamy kroki możliwe do wykonania automatycznie; użytkownik świadomie je zmienia.
    this.zaznaczone.set(new Set(s.plan?.kroki.filter((k) => !k.reczny).map((k) => k.n) ?? []));
  }

  private async dzialaj(akcja: () => Promise<void>): Promise<void> {
    this.pracuje.set(true);
    this.blad.set('');
    try {
      await akcja();
    } catch (e) {
      this.blad.set(this.opisBledu(e));
    } finally {
      this.pracuje.set(false);
    }
  }

  private opisBledu(e: unknown): string {
    const p = problemZBledu(e);
    return p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`;
  }
}
