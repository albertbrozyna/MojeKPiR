import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { ZusMiesiac } from './zus-miesiac';
import {
  SkladkiZus,
  etykietaStatusuZus,
  etykietaWariantuZus,
  komunikatOstrzezeniaZus,
} from './zus-modele';
import { ZusRejestr } from './zus-rejestr';
import { ZusSkladki } from './zus-skladki';

const LISTA = { columns: [], filters: [], sorts: [] };
const zapytaj = vi.fn();

function pole(name: string, type = 'text', editable = true) {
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
    editable,
    visibleWhen: null,
    requiredWhen: null,
  };
}

async function ustal(fixture: ComponentFixture<unknown>) {
  await new Promise((r) => setTimeout(r));
  await fixture.whenStable();
  fixture.detectChanges();
}

function utworz<T>(typ: Type<T>, parametry: Record<string, string> = {}, data = {}) {
  zapytaj.mockReset().mockResolvedValue(true);
  const paramMap = convertToParamMap(parametry);
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      {
        provide: ActivatedRoute,
        useValue: { paramMap: of(paramMap), snapshot: { paramMap, data } },
      },
      { provide: Potwierdzenie, useValue: { zapytaj } },
    ],
  });
  const fixture = TestBed.createComponent(typ);
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  return {
    fixture,
    el,
    http: TestBed.inject(HttpTestingController),
    kliknij: (tekst: string) =>
      [...el.querySelectorAll('button')].find((b) => b.textContent?.includes(tekst))!.click(),
  };
}

const MIESIAC: SkladkiZus = {
  miesiac: '2026-11',
  status: 'Robocze',
  wersja: 0,
  wariant: 'Pelny',
  dniUbezpieczenia: 30,
  razem: '2646.76',
  ostrzezenia: ['zus.ostrzezenie.kpir_otwarty'],
  wersje: [],
};

describe('zus-modele', () => {
  it('tłumaczy kody, a nieznane zostawia bez zmian', () => {
    for (const s of ['Robocze', 'Zatwierdzone', 'WymagaKorekty']) {
      expect(etykietaStatusuZus(s)).toBeTruthy();
    }
    for (const w of [
      'Pelny',
      'PreferencyjnyZus',
      'MalyZusPlus',
      'UlgaNaStart',
      'WakacjeSkladkowe',
      'Zawieszenie',
    ]) {
      expect(etykietaWariantuZus(w)).not.toBe(w);
    }
    for (const k of [
      'brak_ustawien',
      'kpir_otwarty',
      'fundusze_nieogloszone',
      'mzp_brak_danych',
      'mzp_dni',
      'mzp_limit',
      'przychod_ryczaltu',
      'ewidencja_otwarta',
      'rok_w_toku',
      'ulga_za_dlugo',
    ]) {
      expect(komunikatOstrzezeniaZus(`zus.ostrzezenie.${k}`)).not.toContain('zus.');
    }
    expect([
      etykietaStatusuZus('X'),
      etykietaWariantuZus('X'),
      komunikatOstrzezeniaZus('X'),
    ]).toEqual(['X', 'X', 'X']);
  });
});

describe('ZusSkladki', () => {
  it('pokazuje rozliczenie roczne, a błąd innego roku nie zasłania listy', async () => {
    const s = utworz(ZusSkladki);
    s.http.expectOne('/api/v1/zus/skladki/metadane-listy').flush(LISTA);
    const url = '/api/v1/zus/zdrowotna/rozliczenie-roczne';
    s.http
      .expectOne((r) => r.url === url)
      .flush({
        rok: 2026,
        miesiace: 3,
        podstawaObliczen: '50000.00',
        podstawaRoczna: '50000.00',
        skladkaRoczna: '4500.00',
        sumaNaleznych: '1297.62',
        sumaZaplaconych: '0.00',
        doplata: '3202.38',
        zwrot: '0.00',
        termin: '2027-05-20',
        ostrzezenia: ['zus.ostrzezenie.rok_w_toku'],
      });
    await ustal(s.fixture);
    expect(s.el.querySelector('dl')?.textContent).toContain('3202.38');
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('prognoza');

    s.kliknij('Poprzedni rok');
    s.http
      .expectOne((r) => r.url === url)
      .flush({ title: 'Firma nie prowadziła działalności' }, { status: 422, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('dl')).toBeNull();
    expect(s.el.textContent).toContain('Firma nie prowadziła działalności');
    expect(s.el.querySelector('mkp-dynamic-list')).toBeTruthy();
  });
});

describe('ZusMiesiac', () => {
  async function wczytaj(editable = true) {
    const s = utworz(ZusMiesiac, { miesiac: '2026-11' });
    s.http.expectOne('/api/v1/zus/skladki/2026-11').flush(MIESIAC);
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/zus/skladki/metadane-formularza')
      .flush({ pola: [pole('razem', 'money', false), pole('uzasadnienie', 'text', editable)] });
    await ustal(s.fixture);
    return s;
  }

  it('zatwierdza po zgodzie z sumą widzianą na ekranie', async () => {
    const s = await wczytaj();
    expect(s.el.textContent).toContain('Pełny ZUS');
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('księdze');

    zapytaj.mockResolvedValueOnce(false);
    s.kliknij('Zatwierdź składki');
    await ustal(s.fixture);
    s.http.expectNone('/api/v1/zus/skladki/2026-11/zatwierdz');

    s.kliknij('Zatwierdź składki');
    await ustal(s.fixture);
    const z = s.http.expectOne('/api/v1/zus/skladki/2026-11/zatwierdz');
    expect(z.request.body.razem).toBe('2646.76');
    z.flush({ title: 'Składki zmieniły się' }, { status: 409, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('w międzyczasie');

    s.kliknij('Zatwierdź składki');
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/zus/skladki/2026-11/zatwierdz').flush({
      ...MIESIAC,
      status: 'Zatwierdzone',
      wersja: 1,
      wersje: [
        { wersja: 1, zatwierdzonoO: '2026-12-20T10:00:00Z', razem: '2646.76', uzasadnienie: null },
      ],
    });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('zatwierdzone');
    expect(s.el.textContent).toContain('Historia zatwierdzeń');
    expect(s.el.textContent).not.toContain('Zatwierdź korektę');
  });

  it('bez uprawnienia nie ma przycisku zatwierdzania', async () => {
    const s = await wczytaj(false);
    expect(s.el.textContent).not.toContain('Zatwierdź składki');
  });
});

describe('ZusRejestr', () => {
  it('dodaje wpłatę z kluczem idempotencji i odświeża listę', async () => {
    const s = utworz(ZusRejestr, {}, { rodzaj: 'platnosci' });
    s.http.expectOne('/api/v1/zus/platnosci/metadane-formularza').flush({ pola: [pole('kwota')] });
    s.http.expectOne('/api/v1/zus/platnosci/metadane-listy').flush(LISTA);
    await ustal(s.fixture);
    s.http.match((r) => r.url === '/api/v1/zus/platnosci').forEach((r) => r.flush({ items: [] }));
    expect(s.el.textContent).toContain('Nowa wpłata');

    s.el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(s.fixture);
    const blad = s.http.expectOne((r) => r.method === 'POST');
    const klucz = blad.request.headers.get('Idempotency-Key');
    expect(klucz).toBeTruthy();
    blad.flush({ title: 'Zła kwota' }, { status: 400, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Zła kwota');

    s.el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(s.fixture);
    const zapis = s.http.expectOne((r) => r.method === 'POST');
    expect(zapis.request.headers.get('Idempotency-Key')).toBe(klucz);
    zapis.flush({});
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Zapisano');
    s.http.expectOne('/api/v1/zus/platnosci/metadane-listy');
  });

  it('istniejące ustawienie zapisuje pod tą samą datą i pozwala usunąć', async () => {
    const s = utworz(ZusRejestr, { id: 'u1' }, { rodzaj: 'ustawienia' });
    s.http
      .expectOne('/api/v1/zus/ustawienia/metadane-formularza')
      .flush({ pola: [pole('obowiazujeOd', 'date'), pole('bezFunduszy', 'boolean')] });
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/zus/ustawienia')
      .flush({ items: [{ id: 'u1', obowiazujeOd: '2026-10-01', bezFunduszy: true }] });
    await ustal(s.fixture);
    s.el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(s.fixture);
    const zapis = s.http.expectOne((r) => r.method === 'POST');
    expect(zapis.request.body).toMatchObject({ obowiazujeOd: '2026-10-01', bezFunduszy: true });
    zapis.flush({});
    await ustal(s.fixture);

    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    s.kliknij('Usuń');
    await ustal(s.fixture);
    s.http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/u1')).flush(null);
    await ustal(s.fixture);
    expect(nawigacja).toHaveBeenCalledWith('/zus/ustawienia');
  });

  it('usunięty wpis pokazuje komunikat, a istniejącej wpłaty nie da się zapisać', async () => {
    const s = utworz(ZusRejestr, { id: 'p1' }, { rodzaj: 'platnosci' });
    s.http.expectOne('/api/v1/zus/platnosci/metadane-formularza').flush({ pola: [pole('kwota')] });
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/zus/platnosci').flush({ items: [] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('już nie istnieje');
    expect(s.el.querySelector('mkp-dynamic-form')).toBeNull();
  });
});
