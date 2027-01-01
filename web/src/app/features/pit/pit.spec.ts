import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  ZaliczkaPit,
  etykietaFormyPit,
  etykietaStatusuPit,
  komunikatOstrzezeniaPit,
  komunikatSymulacjiPit,
} from './pit-modele';
import { PitRejestr } from './pit-rejestr';
import { PitSymulator } from './pit-symulator';
import { PitZaliczka } from './pit-zaliczka';
import { PitZaliczki } from './pit-zaliczki';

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

function utworz<T>(
  typ: Type<T>,
  parametry: Record<string, string> = {},
  data = {},
  queryParams = {},
) {
  zapytaj.mockReset().mockResolvedValue(true);
  const paramMap = convertToParamMap(parametry);
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      {
        provide: ActivatedRoute,
        useValue: { paramMap: of(paramMap), snapshot: { paramMap, data, queryParams } },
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

const ZALICZKA: ZaliczkaPit = {
  okres: '2026-11',
  status: 'Robocze',
  wersja: 0,
  formaOpodatkowania: 'Skala',
  zaliczka: '1080.00',
  ostrzezenia: ['pit.ostrzezenie.kpir_otwarty'],
  wersje: [],
};

describe('pit-modele', () => {
  it('tłumaczy kody, a nieznane zostawia bez zmian', () => {
    for (const s of ['Robocze', 'Zatwierdzone', 'WymagaKorekty']) {
      expect(etykietaStatusuPit(s)).toBeTruthy();
    }
    expect([etykietaFormyPit('Skala'), etykietaFormyPit('Liniowy')].join()).toContain('PIT-36L');
    for (const k of ['kpir_otwarty', 'brak_spisu', 'rok_w_toku', 'zawieszenie']) {
      expect(komunikatOstrzezeniaPit(`pit.ostrzezenie.${k}`)).not.toContain('pit.');
    }
    expect([etykietaStatusuPit('X'), etykietaFormyPit('X'), komunikatOstrzezeniaPit('X')]).toEqual([
      'X',
      'X',
      'X',
    ]);
  });
});

describe('PitZaliczki', () => {
  it('pokazuje rozliczenie roczne, a błąd innego roku nie zasłania listy', async () => {
    const s = utworz(PitZaliczki);
    s.http.expectOne('/api/v1/pit/zaliczki/metadane-listy').flush(LISTA);
    const url = '/api/v1/pit/rozliczenie-roczne';
    s.http
      .expectOne((r) => r.url === url)
      .flush({
        rok: 2026,
        formaOpodatkowania: 'Skala',
        nadplata: '1712.00',
        termin: '2027-04-30',
        ostrzezenia: ['pit.ostrzezenie.rok_w_toku'],
      });
    await ustal(s.fixture);
    expect(s.el.querySelector('dl')?.textContent).toContain('1712.00');
    expect(s.el.textContent).toContain('PIT-36');
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('prognoza');

    s.kliknij('Następny rok');
    s.http
      .expectOne((r) => r.url === url)
      .flush({ title: 'Firma nie prowadziła działalności' }, { status: 422, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('dl')).toBeNull();
    expect(s.el.textContent).toContain('Firma nie prowadziła działalności');
    expect(s.el.querySelector('mkp-dynamic-list')).toBeTruthy();
  });
});

describe('PitZaliczka', () => {
  async function wczytaj(editable = true) {
    const s = utworz(PitZaliczka, { okres: '2026-11' });
    s.http.expectOne('/api/v1/pit/zaliczki/2026-11').flush(ZALICZKA);
    await ustal(s.fixture);
    s.http
      .expectOne('/api/v1/pit/zaliczki/metadane-formularza')
      .flush({ pola: [pole('zaliczka', 'money', false), pole('uzasadnienie', 'text', editable)] });
    await ustal(s.fixture);
    return s;
  }

  it('zatwierdza po zgodzie z kwotą widzianą na ekranie', async () => {
    const s = await wczytaj();
    expect(s.el.querySelector('[role=note]')?.textContent).toContain('księdze');
    zapytaj.mockResolvedValueOnce(false);
    s.kliknij('Zatwierdź zaliczkę');
    await ustal(s.fixture);
    s.http.expectNone('/api/v1/pit/zaliczki/2026-11/zatwierdz');

    s.kliknij('Zatwierdź zaliczkę');
    await ustal(s.fixture);
    const z = s.http.expectOne('/api/v1/pit/zaliczki/2026-11/zatwierdz');
    expect(z.request.body.zaliczka).toBe('1080.00');
    z.flush({ title: 'Zaliczka zmieniła się' }, { status: 409, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('w międzyczasie');

    s.kliknij('Zatwierdź zaliczkę');
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/pit/zaliczki/2026-11/zatwierdz').flush({
      ...ZALICZKA,
      status: 'Zatwierdzone',
      wersja: 1,
      wersje: [
        {
          wersja: 1,
          zatwierdzonoO: '2026-12-20T10:00:00Z',
          zaliczka: '1080.00',
          uzasadnienie: null,
        },
      ],
    });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('zatwierdzona');
    expect(s.el.textContent).toContain('Historia zatwierdzeń');
  });

  it('bez uprawnienia nie ma przycisku zatwierdzania', async () => {
    const s = await wczytaj(false);
    expect(s.el.textContent).not.toContain('Zatwierdź zaliczkę');
  });
});

describe('PitRejestr', () => {
  it('dodaje odliczenie z kluczem idempotencji i pokazuje straty', async () => {
    const s = utworz(PitRejestr, {}, { rodzaj: 'odliczenia' });
    s.http.expectOne('/api/v1/pit/odliczenia/metadane-formularza').flush({ pola: [pole('kwota')] });
    s.http.expectOne('/api/v1/pit/odliczenia/metadane-listy').flush(LISTA);
    s.http.expectOne('/api/v1/pit/straty/metadane-listy').flush(LISTA);
    await ustal(s.fixture);
    s.http
      .match((r) => /pit\/(odliczenia|straty)$/.test(r.url))
      .forEach((r) => r.flush({ items: [] }));
    expect(s.el.textContent).toContain('Straty z lat ubiegłych');

    const wyslij = () =>
      s.el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    wyslij();
    await ustal(s.fixture);
    const blad = s.http.expectOne((r) => r.method === 'POST');
    const klucz = blad.request.headers.get('Idempotency-Key');
    expect(klucz).toBeTruthy();
    blad.flush({ title: 'Zła kwota' }, { status: 400, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('Zła kwota');
    wyslij();
    await ustal(s.fixture);
    const zapis = s.http.expectOne((r) => r.method === 'POST');
    expect(zapis.request.headers.get('Idempotency-Key')).toBe(klucz);
    zapis.flush({});
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Zapisano');
  });

  it('istniejącą wpłatę można tylko usunąć', async () => {
    const s = utworz(PitRejestr, { id: 'w1' }, { rodzaj: 'wplaty' });
    s.http.expectOne('/api/v1/pit/wplaty/metadane-formularza').flush({ pola: [pole('kwota')] });
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/pit/wplaty').flush({ items: [{ id: 'w1', kwota: '10.00' }] });
    await ustal(s.fixture);
    expect(s.el.querySelector('mkp-dynamic-form button[type=submit]')).toBeNull();

    const nawigacja = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    s.kliknij('Usuń');
    await ustal(s.fixture);
    s.http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/w1')).flush(null);
    await ustal(s.fixture);
    expect(nawigacja).toHaveBeenCalledWith('/pit/wplaty');
  });

  it('wpłaty VAT korzystają ze swoich adresów i przyjmują okres z rozliczenia', async () => {
    const s = utworz(
      PitRejestr,
      {},
      { modul: 'vat', rodzaj: 'wplaty' },
      { okres: '2026-11', kwota: '230.00' },
    );
    s.http
      .expectOne('/api/v1/vat/wplaty/metadane-formularza')
      .flush({ pola: [pole('okres'), pole('kwota')] });
    s.http.expectOne('/api/v1/vat/wplaty/metadane-listy').flush(LISTA);
    await ustal(s.fixture);
    s.http.match((r) => r.url === '/api/v1/vat/wplaty').forEach((r) => r.flush({ items: [] }));
    expect(s.el.textContent).toContain('Wpłaty VAT');
    expect(s.el.textContent).not.toContain('Straty z lat ubiegłych');
    s.el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(s.fixture);
    const zapis = s.http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/vat/wplaty');
    expect(zapis.request.body).toMatchObject({ okres: '2026-11', kwota: '230.00' });
  });

  it('usunięty wpis pokazuje komunikat', async () => {
    const s = utworz(PitRejestr, { id: 'w1' }, { rodzaj: 'wplaty' });
    s.http.expectOne('/api/v1/pit/wplaty/metadane-formularza').flush({ pola: [pole('kwota')] });
    await ustal(s.fixture);
    s.http.expectOne('/api/v1/pit/wplaty').flush({ items: [] });
    await ustal(s.fixture);
    expect(s.el.textContent).toContain('już nie istnieje');
    expect(s.el.querySelector('mkp-dynamic-form')).toBeNull();
  });
});

describe('PitSymulator', () => {
  const URL = '/api/v1/pit/symulacja';
  const zalozenia = { rok: 2026, udzial: '33.5' };
  const forma = (kod: string, obciazenie: string) => ({
    forma: kod,
    skladkaZdrowotna: '1.00',
    odliczonaZdrowotna: '0.00',
    podstawa: '2',
    podatek: '3',
    obciazenie,
    doDyspozycji: '5.00',
    ostrzezenia: kod === 'Ryczalt' ? ['pit.symulacja.warunki_ryczaltu'] : [],
  });
  const wynik = {
    rok: 2026,
    przychod: '90000.00',
    koszty: '0.00',
    miesiaceKsiegi: 2,
    prognoza: true,
    skladkiSpoleczne: '10.00',
    fundusze: '1.00',
    formy: [forma('Ryczalt', '14.00'), forma('Skala', '15.00')],
    zalozenia: ['pit.symulacja.zalozenie.bez_remanentu'],
    ostrzezenia: ['pit.symulacja.kwoty_poprzedniego_roku'],
    zastrzezenie: 'To szacunek.',
  };

  async function start(uprawnienia: string[]) {
    const s = utworz(PitSymulator);
    s.http.expectOne(URL + '/metadane-formularza').flush({
      pola: [pole('rok', 'integer'), pole('udzial', 'decimal')],
    });
    s.http
      .expectOne(URL + '/scenariusze')
      .flush({ items: [{ id: 's1', nazwa: 'Ryczałt', zalozenia }] });
    s.http.expectOne((r) => r.url.includes('uprawnienia')).flush(uprawnienia);
    await ustal(s.fixture);
    return s;
  }

  it('porównuje formy i pokazuje założenia, ostrzeżenia i zastrzeżenie', async () => {
    const s = await start([]);
    s.el.querySelector('mkp-dynamic-form form')!.dispatchEvent(new Event('submit'));
    await ustal(s.fixture);
    const z = s.http.expectOne((r) => r.method === 'POST' && r.url === URL);
    expect(z.request.body.rok).toBe(new Date().getFullYear());
    z.flush(wynik);
    await ustal(s.fixture);
    expect(s.el.querySelectorAll('tbody tr').length).toBe(2);
    expect(s.el.querySelector('tbody tr')?.textContent).toContain('najniższe obciążenie');
    for (const t of ['proporcjonalnie', 'poprzedniego roku', 'remanentów', 'To szacunek.']) {
      expect(s.el.textContent).toContain(t);
    }
    expect(s.el.textContent).not.toContain('Zapisz założenia');
    expect(komunikatSymulacjiPit('nowy')).toBe('nowy');
  });

  it('zapisuje, otwiera i usuwa scenariusz', async () => {
    const s = await start(['pit.symulacja']);
    const nazwa = s.el.querySelector<HTMLInputElement>('.pasek input')!;
    nazwa.value = 'Nowy';
    nazwa.dispatchEvent(new Event('input'));
    await ustal(s.fixture);
    s.kliknij('Zapisz założenia');
    await ustal(s.fixture);
    const zapis = s.http.expectOne((r) => r.method === 'POST' && r.url === URL + '/scenariusze');
    expect(zapis.request.body.nazwa).toBe('Nowy');
    zapis.flush({});
    await ustal(s.fixture);
    s.http
      .expectOne(URL + '/scenariusze')
      .flush({ items: [{ id: 's2', nazwa: 'Nowy', zalozenia }] });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=status]')?.textContent).toContain('Zapisano');

    s.kliknij('Otwórz');
    await ustal(s.fixture);
    const symulacja = s.http.expectOne((r) => r.method === 'POST' && r.url === URL);
    expect(symulacja.request.body).toEqual(zalozenia);
    symulacja.flush({ title: 'Złe dane' }, { status: 400, statusText: 'x' });
    await ustal(s.fixture);
    expect(s.el.querySelector('[role=alert]')?.textContent).toContain('Złe dane');

    s.kliknij('Usuń');
    await ustal(s.fixture);
    s.http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/s2')).flush(null);
    await ustal(s.fixture);
    s.http.expectOne(URL + '/scenariusze').flush({ items: [] });
    await ustal(s.fixture);
    expect(s.el.textContent).not.toContain('Zapisane scenariusze');
  });
});
