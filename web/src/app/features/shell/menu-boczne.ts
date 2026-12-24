import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map } from 'rxjs';
import { Ikona } from '../../shared/ui/ikona';
import { GrupaMenu, grupaAdresu } from './grupy-menu';

/** Menu główne: grupy zwijane, bieżąca zawsze otwarta, szukanie po nazwie (bez polskich znaków też). */
@Component({
  selector: 'mkp-menu-boczne',
  imports: [RouterLink, RouterLinkActive, Ikona],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <label class="szukaj">
      <mkp-ikona nazwa="szukaj" />
      <input
        type="search"
        [value]="fraza()"
        (input)="szukaj($event)"
        placeholder="Szukaj w menu"
        i18n-placeholder
        aria-label="Szukaj w menu"
        i18n-aria-label
      />
    </label>
    <nav aria-label="Menu główne" i18n-aria-label>
      @for (g of widoczne(); track g.nazwa; let i = $index) {
        <section [style.--odcien]="g.odcien">
          <h2>
            <button
              type="button"
              class="grupa"
              [attr.aria-expanded]="otwarta(g.nazwa)"
              [attr.aria-controls]="'menu-grupa-' + i"
              (click)="przelacz(g.nazwa)"
            >
              {{ g.nazwa }}
              <mkp-ikona nazwa="strzalka" />
            </button>
          </h2>
          <div class="zwijane" [class.otwarte]="otwarta(g.nazwa)" [id]="'menu-grupa-' + i">
            <ul>
              @for (p of g.pozycje; track p.kod) {
                <li>
                  <a
                    [routerLink]="p.sciezka"
                    routerLinkActive="aktywna"
                    [routerLinkActiveOptions]="{ exact: maPodstrone(p.sciezka) }"
                    ariaCurrentWhenActive="page"
                    ><mkp-ikona [nazwa]="p.ikona" />{{ p.etykieta }}</a
                  >
                </li>
              }
            </ul>
          </div>
        </section>
      } @empty {
        <p class="pusto" role="status" i18n>Nic nie pasuje.</p>
      }
    </nav>
  `,
  styleUrl: './menu-boczne.scss',
})
export class MenuBoczne {
  readonly grupy = input.required<GrupaMenu[]>();

  private readonly router = inject(Router);
  private readonly adres = toSignal(
    this.router.events.pipe(
      filter((z) => z instanceof NavigationEnd),
      map((z) => z.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );
  private readonly przelaczone = signal<ReadonlyMap<string, boolean>>(new Map());
  protected readonly fraza = signal('');

  private readonly biezaca = computed(() => grupaAdresu(this.grupy(), this.adres()));

  protected readonly widoczne = computed(() => {
    const szukane = uprosc(this.fraza());
    if (szukane === '') {
      return this.grupy();
    }
    return this.grupy()
      .map((g) => ({
        ...g,
        pozycje: uprosc(g.nazwa).includes(szukane)
          ? g.pozycje
          : g.pozycje.filter((p) => uprosc(p.etykieta).includes(szukane)),
      }))
      .filter((g) => g.pozycje.length > 0);
  });

  protected otwarta(nazwa: string): boolean {
    return (
      this.fraza().trim() !== '' || (this.przelaczone().get(nazwa) ?? nazwa === this.biezaca())
    );
  }

  protected przelacz(nazwa: string): void {
    const otwarta = this.otwarta(nazwa);
    this.przelaczone.update((m) => new Map(m).set(nazwa, !otwarta));
  }

  protected szukaj(zdarzenie: Event): void {
    this.fraza.set((zdarzenie.target as HTMLInputElement).value);
  }

  /** Pozycja, pod którą leży inna pozycja menu (`/firma` i `/firma/wydruki`), podświetla się tylko dla własnego adresu. */
  protected maPodstrone(sciezka: string): boolean {
    return (
      this.grupy().some((g) => g.pozycje.some((p) => p.sciezka.startsWith(`${sciezka}/`))) &&
      this.grupy().some((g) =>
        g.pozycje.some(
          (p) => p.sciezka.startsWith(`${sciezka}/`) && this.adres().startsWith(p.sciezka),
        ),
      )
    );
  }
}

function uprosc(tekst: string): string {
  return tekst.trim().toLowerCase().replace(/ł/g, 'l').normalize('NFD').replace(/\p{M}/gu, '');
}
