import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KategorieKosztow } from './kategorie-kosztow';
import { ZakupEkran } from './zakup';
import {
  daneZakupu,
  etykietaStatusuZakupu,
  komunikatOstrzezeniaZakupu,
  tytulZakupu,
  wartosciZakupu,
  type DokumentZakupu,
} from './zakup-formularz';
import { ZakupyLista } from './zakupy-lista';

function pole(name: string, type = 'text', reszta: Record<string, unknown> = {}) {
  return {
    name,
    type,
    label: name,
    order: 1,
    section: null,
    required: false,
    minLength: null,
    maxLength: null,
    min: null,
    max: null,
    pattern: null,
    options: null,
    lookupSource: null,
    visible: true,
    editable: true,
    visibleWhen: null,
    requiredWhen: null,
    ...reszta,
  };
}

function akcja(id: string, label: string, enabled = true, disabledReason: string | null = null) {
  return { id, label, method: 'POST', href: '', enabled, disabledReason };
}

/** Dokończenie obietnic po odpowiedzi HTTP i odświeżenie widoku. */
async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

const ID = '44444444-4444-4444-4444-444444444444';
const DOSTAWCA = { nazwa: 'Dostawca SA', nip: '123', kodKraju: 'PL', adresL1: 'x', adresL2: null };

const ZAKUP: DokumentZakupu = {
  id: ID,
  typDokumentu: 'FZ',
  status: 'Szkic',
  numerObcy: 'FV 7/2026',
  dataWystawienia: '2026-12-10',
  dostawca: DOSTAWCA,
  kontrahentId: null,
  waluta: 'PLN',
  pozycje: [{ lp: 1, opis: 'Hosting', netto: '100.00' }],
  nettoRazem: '100.00',
  vatRazem: '23.00',
  bruttoRazem: '123.00',
  vatOdliczony: '23.00',
  kosztRazem: '100.00',
  powodAnulowania: null,
  ostrzezenia: ['zakup.ostrzezenie.brak_statusu_vat'],
  duplikaty: [
    {
      id: 'd1',
      numerObcy: 'FV 6/2026',
      dataWystawienia: '2026-12-09',
      bruttoRazem: '123.00',
      status: 'Zatwierdzony',
      kryterium: 'kwota',
      twardy: false,
    },
  ],
};

const META = { pola: [pole('numerObcy')], polaPozycji: [pole('opis')] };

function utworz(id: string | null, typ: string | null = null, koryguje: string | null = null) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(true) } },
      {
        provide: ActivatedRoute,
        useValue: {
          snapshot: {
            paramMap: { get: () => id },
            queryParamMap: { get: (k: string) => (k === 'typ' ? typ : koryguje) },
          },
          paramMap: of({ get: () => id }),
        },
      },
    ],
  });
  const http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(ZakupEkran);
  fixture.detectChanges();
  return { fixture, http, el: fixture.nativeElement as HTMLElement };
}

describe('ZakupEkran', () => {
  type Srodowisko = ReturnType<typeof utworz>;

  async function wczytaj(s: Srodowisko, akcje: unknown[], zmiany: Partial<DokumentZakupu> = {}) {
    s.http.expectOne(`/api/v1/zakupy/${ID}`).flush({
      data: { ...ZAKUP, ...zmiany },
      _actions: akcje,
    });
    await ustal(s.fixture);
    s.http.expectOne((r) => r.url === '/api/v1/zakupy/metadane-formularza').flush(META);
    await ustal(s.fixture);
    s.fixture.detectChanges();
  }

  function kliknij(s: Srodowisko, tekst: string) {
    const b = [...s.el.querySelectorAll('button')].find((x) => x.textContent?.includes(tekst));
    expect(b, tekst).toBeTruthy();
    b!.click();
  }

  it('pokazuje panel załączników, a jego akcji nie powtarza w pasku', async () => {
    const s = utworz(ID);
    const href = `/api/v1/zalaczniki?wlascicielTyp=dokument-zakupu&wlascicielId=${ID}`;
    await wczytaj(s, [
      { ...akcja('zalaczniki', 'Załączniki'), method: 'GET', href },
      akcja('dodaj-zalacznik', 'Dodaj załącznik'),
    ]);
    s.http.expectOne((r) => r.urlWithParams.startsWith('/api/v1/zalaczniki?')).flush({ items: [] });
    await ustal(s.fixture);
    expect(s.el.querySelector('mkp-zalaczniki-panel input[type=file]')).not.toBeNull();
    expect(s.el.querySelector('mkp-action-bar')).toBeNull();
  });

  it('nowy dokument z pliku KSeF: wypełnia pola, zmienia typ na korektę i zachowuje dostawcę spoza kartoteki', async () => {
    const s = utworz(null);
    s.http.expectOne((r) => r.url === '/api/v1/zakupy/metadane-formularza').flush(META);
    await ustal(s.fixture);
    const pole = s.el.querySelector<HTMLInputElement>('[data-testid=plik-ksef]')!;
    Object.defineProperty(pole, 'files', { value: [new File(['<a/>'], 'f.xml')] });
    pole.dispatchEvent(new Event('change'));
    s.fixture.detectChanges();
    kliknij(s, 'Wczytaj dane');
    s.http.expectOne('/api/v1/zakupy/ksef/odczyt').flush({
      struktura: 'FA (3)',
      typ: 'FZK',
      dane: {
        numerObcy: 'KOR/1',
        kontrahentId: null,
        dostawca: DOSTAWCA,
        pozycje: [{ opis: 'Rabat' }, { opis: 'Zwrot' }],
      },
      bruttoFaktury: '-10.00',
      uwagi: [],
      bledyPliku: [],
    });
    await ustal(s.fixture);
    s.http
      .expectOne(
        (r) => r.url === '/api/v1/zakupy/metadane-formularza' && r.params.get('typ') === 'FZK',
      )
      .flush(META);
    await ustal(s.fixture);
    await ustal(s.fixture);
    expect(s.el.querySelector('h1')?.textContent).toContain('Korekta zakupu');
    expect(s.el.textContent).toContain('Dostawca SA');
    expect(s.el.querySelectorAll('section.pozycja').length).toBe(2);
    kliknij(s, 'Zapisz szkic');
    await ustal(s.fixture);
    const zapis = s.http.expectOne((r) => r.url === '/api/v1/zakupy' && r.method === 'POST');
    expect(zapis.request.params.get('typ')).toBe('FZK');
    expect(zapis.request.body).toMatchObject({ numerObcy: 'KOR/1', dostawca: DOSTAWCA });
  });

  it('nowy dokument z szablonu w stanie nawigacji ma jego pozycje i termin', async () => {
    const stan = vi.spyOn(Location.prototype, 'getState').mockReturnValue({
      szablonZakupu: {
        naglowek: { terminPlatnosci: '2026-11-10' },
        pozycje: [{ opis: 'Kapitał' }, { opis: 'Odsetki' }],
      },
    });
    const s = utworz(null);
    s.http.expectOne((r) => r.url === '/api/v1/zakupy/metadane-formularza').flush(META);
    await ustal(s.fixture);
    stan.mockRestore();
    s.fixture.detectChanges();
    kliknij(s, 'Zapisz szkic');
    await ustal(s.fixture);
    const zadanie = s.http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/zakupy');
    expect(zadanie.request.body.pozycje).toMatchObject([{ opis: 'Kapitał' }, { opis: 'Odsetki' }]);
  });

  it('rachunku nie wypełnia się plikiem KSeF', async () => {
    const s = utworz(null, 'RACH');
    s.http.expectOne((r) => r.url === '/api/v1/zakupy/metadane-formularza').flush(META);
    await ustal(s.fixture);
    expect(s.el.querySelector('mkp-wczytaj-z-ksef')).toBeNull();
  });

  it('nowy rachunek: wysyła typ i przechodzi do zapisanego dokumentu', async () => {
    const s = utworz(null, 'RACH');
    s.http.expectOne((r) => r.url === '/api/v1/zakupy/metadane-formularza').flush(META);
    await ustal(s.fixture);
    s.fixture.detectChanges();
    expect(s.el.querySelector('h1')?.textContent).toContain('Rachunek');
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    kliknij(s, 'Zapisz szkic');
    await ustal(s.fixture);
    const zadanie = s.http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/zakupy');
    expect(zadanie.request.params.get('typ')).toBe('RACH');
    expect(zadanie.request.headers.has('Idempotency-Key')).toBe(true);
    zadanie.flush({ id: ID });
    await ustal(s.fixture);
    expect(nawiguj).toHaveBeenCalledWith(['/zakupy', ID]);
  });

  it('korekta: metadane wg typu i odwołanie do dokumentu korygowanego w danych', async () => {
    const s = utworz(null, 'FZK', ID);
    const meta = s.http.expectOne((r) => r.url === '/api/v1/zakupy/metadane-formularza');
    expect(meta.request.params.get('typ')).toBe('FZK');
    const lookup = { lookupSource: 'dokument-zakupu' };
    const pola = [pole('numerObcy'), pole('korekta.korygowanyId', 'lookup', lookup)];
    meta.flush({ ...META, pola });
    await ustal(s.fixture);
    s.http.expectOne(`/api/v1/zakupy/${ID}`).flush({ data: ZAKUP, _actions: [] });
    await ustal(s.fixture);
    expect(s.el.querySelector('h1')?.textContent).toContain('Korekta zakupu');
    expect(s.el.textContent).toContain('Wpisz różnice');
    expect(s.el.querySelector<HTMLInputElement>('mkp-pole-lookup input')?.value).toContain(
      'FV 7/2026',
    );
    kliknij(s, 'Zapisz szkic');
    await ustal(s.fixture);
    const zadanie = s.http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/zakupy');
    expect(zadanie.request.params.get('typ')).toBe('FZK');
    expect(zadanie.request.body.korekta).toEqual({ korygowanyId: ID });
  });

  it('zatwierdzony dokument: lista korekt i przejście do nowej korekty', async () => {
    const s = utworz(ID);
    const k = { id: 'k1', numerObcy: 'KOR/1', dataWystawienia: '2026-12-20', bruttoRazem: '-10' };
    await wczytaj(s, [akcja('koryguj', 'Wprowadź korektę')], {
      status: 'Zatwierdzony',
      korekty: [{ ...k, status: 'Zatwierdzony' }],
      korekta: { korygowanyId: null, korygowanyNumer: 'STARA/1' },
    });
    expect(s.el.querySelector('a[href="/zakupy/k1"]')?.textContent).toContain('KOR/1');
    expect(s.el.textContent).toContain('STARA/1');
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    kliknij(s, 'Wprowadź korektę');
    await ustal(s.fixture);
    expect(nawiguj).toHaveBeenCalledWith(['/zakupy/nowy'], {
      queryParams: { typ: 'FZK', koryguje: ID },
    });
  });

  it('szkic: koszt, ostrzeżenie, możliwy duplikat i jego potwierdzenie', async () => {
    const s = utworz(ID);
    await wczytaj(s, [akcja('edytuj', 'Edytuj'), akcja('nie_duplikat', 'To nie duplikat')]);
    expect(s.el.textContent).toContain('Dostawca SA');
    expect(s.el.textContent).toContain('Ustaw status VAT');
    expect(s.el.textContent).toContain('możliwy duplikat');
    expect(s.el.querySelector('dl')?.textContent).toContain('100.00 PLN');
    kliknij(s, 'To nie duplikat');
    await ustal(s.fixture);
    s.http.expectOne(`/api/v1/zakupy/${ID}/nie-duplikat`).flush({});
    await ustal(s.fixture);
    await wczytaj(s, [akcja('edytuj', 'Edytuj')], { duplikaty: [] });
    expect(s.el.textContent).toContain('to nie duplikat');
    s.http.verify();
  });

  it('błędy serwera trafiają do nagłówka i właściwej pozycji', async () => {
    const s = utworz(ID);
    await wczytaj(s, [akcja('edytuj', 'Edytuj')]);
    kliknij(s, 'Przelicz');
    await ustal(s.fixture);
    s.http
      .expectOne((r) => r.url === '/api/v1/zakupy/przelicz' && r.params.get('id') === ID)
      .flush(
        {
          title: 'Błąd',
          errors: { numerObcy: ['Zły numer'], 'pozycje[0].opis': ['Zły opis'] },
        },
        { status: 400, statusText: 'Bad Request' },
      );
    await ustal(s.fixture);
    s.fixture.detectChanges();
    expect(s.el.textContent).toContain('Zły numer');
    expect(s.el.querySelector('section.pozycja')?.textContent).toContain('Zły opis');
  });

  it('zatwierdzony: tylko odczyt, anulowanie wymaga powodu', async () => {
    const s = utworz(ID);
    await wczytaj(
      s,
      [
        akcja('edytuj', 'Edytuj', false, 'Dokument nie jest szkicem.'),
        akcja('anuluj', 'Anuluj dokument'),
      ],
      { status: 'Zatwierdzony', duplikaty: [], ostrzezenia: [] },
    );
    expect(s.el.textContent).not.toContain('Zapisz szkic');
    kliknij(s, 'Anuluj dokument');
    s.fixture.detectChanges();
    const potwierdz = [...s.el.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Potwierdź anulowanie'),
    )!;
    expect(potwierdz.disabled).toBe(true);
    const input = s.el.querySelector<HTMLInputElement>('section[aria-label^="Anulowanie"] input')!;
    input.value = ' Zła kwota ';
    input.dispatchEvent(new Event('input'));
    s.fixture.detectChanges();
    potwierdz.click();
    await ustal(s.fixture);
    const zadanie = s.http.expectOne(`/api/v1/zakupy/${ID}/anuluj`);
    expect(zadanie.request.body).toEqual({ powod: 'Zła kwota' });
    zadanie.flush({});
    await ustal(s.fixture);
    await wczytaj(s, [], { status: 'Anulowany', powodAnulowania: 'Zła kwota', duplikaty: [] });
    expect(s.el.textContent).toContain('Anulowany');
    expect(s.el.textContent).toContain('Zła kwota');
  });

  it('zatwierdzenie i usunięcie po potwierdzeniu', async () => {
    const s = utworz(ID);
    await wczytaj(s, [akcja('zatwierdz', 'Zatwierdź'), akcja('usun', 'Usuń szkic')]);
    kliknij(s, 'Zatwierdź');
    await ustal(s.fixture);
    s.http
      .expectOne(`/api/v1/zakupy/${ID}/zatwierdz`)
      .flush(
        { title: 'Ten dokument jest już wprowadzony' },
        { status: 409, statusText: 'Conflict' },
      );
    await ustal(s.fixture);
    s.fixture.detectChanges();
    expect(s.el.querySelector('[role="alert"]')).toBeTruthy();
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    kliknij(s, 'Usuń szkic');
    await ustal(s.fixture);
    s.http.expectOne((r) => r.method === 'DELETE' && r.url === `/api/v1/zakupy/${ID}`).flush(null);
    await ustal(s.fixture);
    expect(nawiguj).toHaveBeenCalledWith(['/zakupy']);
  });
});

describe('funkcje formularza zakupu', () => {
  it('dostawca spoza kartoteki zostaje, dopóki nie wybrano kontrahenta', () => {
    expect(daneZakupu({ kontrahentId: null }, [], DOSTAWCA)['dostawca']).toBe(DOSTAWCA);
    expect(daneZakupu({ kontrahentId: 'k' }, [], DOSTAWCA)['dostawca']).toBeNull();
  });

  it('kurs z tabeli nie jest wpisywany jako ręczny', () => {
    const kurs = { kurs: '4.25', dataTabeli: null, numerTabeli: null, uzasadnienie: null };
    expect(wartosciZakupu({ ...ZAKUP, kurs: { ...kurs, zrodlo: 'Nbp' } })['kursReczny']).toBeNull();
    expect(wartosciZakupu({ ...ZAKUP, kurs: { ...kurs, zrodlo: 'Reczny' } })['kursReczny']).toBe(
      '4.25',
    );
  });

  it('etykiety i nieznane kody', () => {
    expect(etykietaStatusuZakupu('Szkic')).toBe('Szkic');
    expect(tytulZakupu('PAR')).toBe('Paragon z NIP');
    for (const t of ['FZK', 'DW', 'NOTA', 'WB']) {
      expect(tytulZakupu(t)).not.toBe(t);
    }
    expect(tytulZakupu('PLUGIN')).toBe('PLUGIN');
    expect(komunikatOstrzezeniaZakupu('inny.kod')).toBe('inny.kod');
    for (const k of [
      'brak_prawa_do_odliczenia',
      'paragon_powyzej_progu',
      'paragon_po_terminie',
      'procent_inny_niz_kategoria',
      'vat_inny_niz_stawka',
      'vat_9m',
      'vat_ue_dostawcy',
    ]) {
      expect(komunikatOstrzezeniaZakupu(`zakup.ostrzezenie.${k}`)).not.toContain('zakup.');
    }
  });
});

describe('ZakupyLista', () => {
  it('ma skróty do nowych dokumentów i kategorii', () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const fixture = TestBed.createComponent(ZakupyLista);
    fixture.detectChanges();
    const linki = [...(fixture.nativeElement as HTMLElement).querySelectorAll('a')].map((a) =>
      a.getAttribute('href'),
    );
    expect(linki).toEqual(
      expect.arrayContaining([
        '/zakupy/nowy',
        '/zakupy/nowy?typ=RACH',
        '/zakupy/nowy?typ=DW',
        '/kategorie-kosztow',
      ]),
    );
  });
});

describe('KategorieKosztow', () => {
  const pola = [
    pole('kod'),
    pole('nazwa'),
    pole('poleKpir', 'enum', {
      options: [{ value: 'pozostale_wydatki', label: 'Pozostałe wydatki' }],
    }),
    pole('procentVat', 'decimal'),
    pole('procentKup', 'decimal'),
    pole('aktywna', 'bool'),
  ];
  const kat = (kod: string, id: string | null, wbudowana = true) => ({
    id,
    kod,
    nazwa: `Nazwa ${kod}`,
    poleKpir: 'pozostale_wydatki',
    procentVat: '100',
    procentKup: '100',
    aktywna: true,
    wbudowana,
  });

  function start(editable = true) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: Potwierdzenie, useValue: { zapytaj: () => Promise.resolve(true) } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KategorieKosztow);
    fixture.detectChanges();
    const odpowiedz = async () => {
      http
        .expectOne('/api/v1/kategorie-kosztow/metadane-formularza')
        .flush({ pola: pola.map((p) => ({ ...p, editable })) });
      http
        .expectOne((r) => r.method === 'GET' && r.url === '/api/v1/kategorie-kosztow')
        .flush([kat('telefon', null), kat('paliwo', 'k1'), kat('szkolenia', 'k2', false)]);
      await ustal(fixture);
      fixture.detectChanges();
    };
    return { http, fixture, odpowiedz, el: fixture.nativeElement as HTMLElement };
  }

  it('zmiana wbudowanej tworzy nadpisanie z tym samym kodem, a przywrócenie je usuwa', async () => {
    const s = start();
    await s.odpowiedz();
    expect(s.el.textContent).toContain('Domyślna');
    expect(s.el.textContent).toContain('Zmieniona');
    expect(s.el.textContent).toContain('Własna');
    expect(s.el.textContent).toContain('Pozostałe wydatki');
    const wiersz = s.el.querySelectorAll('tbody tr')[0]!;
    wiersz.querySelector('button')!.click();
    s.fixture.detectChanges();
    await ustal(s.fixture);
    s.el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await ustal(s.fixture);
    const zapis = s.http.expectOne(
      (r) => r.method === 'POST' && r.url === '/api/v1/kategorie-kosztow',
    );
    expect(zapis.request.body.kod).toBe('telefon');
    zapis.flush({});
    await ustal(s.fixture);
    await s.odpowiedz();

    [...s.el.querySelectorAll('button')]
      .find((b) => b.textContent?.includes('Przywróć domyślną'))!
      .click();
    await ustal(s.fixture);
    s.http
      .expectOne((r) => r.method === 'DELETE' && r.url === '/api/v1/kategorie-kosztow/k1')
      .flush(null);
    await ustal(s.fixture);
    await s.odpowiedz();
    s.http.verify();
  });

  it('bez uprawnienia tylko lista', async () => {
    const s = start(false);
    await s.odpowiedz();
    expect(s.el.querySelectorAll('tbody tr').length).toBe(3);
    expect(s.el.querySelector('button')).toBeNull();
  });
});
