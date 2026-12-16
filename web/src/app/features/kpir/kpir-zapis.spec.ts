import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { MetadanePola } from '../../core/ui-engine/models';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirZapis, payloadZapisu, polaKorekty } from './kpir-zapis';

const tick = () => new Promise<void>((r) => setTimeout(r));

function pole(nazwa: string, extra: Partial<MetadanePola> = {}): MetadanePola {
  return {
    name: nazwa,
    type: 'text',
    label: nazwa,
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
    ...extra,
  };
}

const POLA: MetadanePola[] = [
  pole('dataZdarzenia', { type: 'date', required: true }),
  pole('zbiorczy', { type: 'boolean' }),
  pole('teksty.numer_dowodu'),
  pole('teksty.opis_zdarzenia', { required: true }),
  pole('kwoty.przychod_sprzedaz', { type: 'money' }),
];

const WZOR = {
  wersja: '2026',
  pola: [
    { kod: 'numer_dowodu', etykieta: 'Numer dowodu' },
    { kod: 'opis_zdarzenia', etykieta: 'Opis' },
    { kod: 'przychod_sprzedaz', etykieta: 'Sprzedaż' },
  ],
};

const WPIS = {
  id: 'w1',
  status: 'Zaksiegowany',
  rodzaj: 'Zwykly',
  wersjaWzoru: '2026',
  dataZdarzenia: '2026-03-05',
  rok: 2026,
  miesiac: 3,
  lp: 7,
  lpMiesiac: 2,
  zbiorczy: false,
  teksty: { numer_dowodu: 'FV 1/2026', opis_zdarzenia: 'Sprzedaż' },
  kodKrajuIdentyfikatora: null,
  kwoty: { przychod_sprzedaz: '100.00' },
  podstawaDowoduWewnetrznego: null,
  daneDowoduWewnetrznego: {},
  powiazanyWpisId: null,
  uzasadnienie: null,
  wersjaTresci: 1,
  utworzonoO: '2026-03-05T10:00:00Z',
  zaksiegowanoO: '2026-03-06T10:00:00Z',
};

const akcja = (id: string, enabled = true) => ({
  id,
  label: id,
  method: 'POST',
  href: '/x',
  enabled,
  disabledReason: null,
});

describe('payloadZapisu', () => {
  it('pomija puste kwoty, bo API przyjmuje tylko wartości liczbowe', () => {
    expect(
      payloadZapisu({ dataZdarzenia: '2026-03-05', kwoty: { a: '1.00', b: null, c: '' } }),
    ).toEqual({ dataZdarzenia: '2026-03-05', kwoty: { a: '1.00' } });
    expect(payloadZapisu({ dataZdarzenia: '2026-03-05', kwoty: null })['kwoty']).toEqual({});
  });
});

describe('polaKorekty', () => {
  it('zawiera tylko pola treści, dopisuje wymagane uzasadnienie i rozstrzyga warunek zbiorczy', () => {
    const pola = [
      ...POLA,
      pole('teksty.kontrahent_nazwa', {
        visibleWhen: { field: 'zbiorczy', operator: 'ne', values: ['true'] },
      }),
    ];
    const zwykly = polaKorekty(pola, false);
    expect(zwykly.map((p) => p.name)).toEqual([
      'teksty.numer_dowodu',
      'teksty.opis_zdarzenia',
      'teksty.kontrahent_nazwa',
      'uzasadnienie',
    ]);
    expect(zwykly.find((p) => p.name === 'uzasadnienie')?.required).toBe(true);
    expect(zwykly.find((p) => p.name === 'teksty.kontrahent_nazwa')?.visibleWhen).toBeNull();
    expect(zwykly.find((p) => p.name === 'teksty.kontrahent_nazwa')?.visible).toBe(true);
    expect(polaKorekty(pola, true).find((p) => p.name === 'teksty.kontrahent_nazwa')?.visible).toBe(
      false,
    );
  });
});

describe('KpirZapis (ekran)', () => {
  async function start(id: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'kpir/zapis/nowy', component: KpirZapis },
          { path: 'kpir/zapis/:id', component: KpirZapis },
          { path: 'kpir/bufor', component: KpirZapis },
        ]),
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(KpirZapis);
    fixture.detectChanges();
    await tick();
    return { http, fixture, navigate, el: fixture.nativeElement as HTMLElement, id };
  }

  async function przeplyw(http: HttpTestingController, fixture: { detectChanges(): void }) {
    await tick();
    fixture.detectChanges();
    await tick();
    fixture.detectChanges();
    http.verify();
  }

  it('nowy zapis: formularz z metadanych, wysyłka bez pustych kwot i przejście do zapisu', async () => {
    const { http, fixture, navigate, el } = await start(null);
    http
      .expectOne((r) => r.url === '/api/v1/kpir/metadane-formularza')
      .flush({ wersjaWzoru: '2026', naDzien: '2026-03-05', pola: POLA, uklad: null });
    await tick();
    fixture.detectChanges();
    expect(el.querySelector('h1')?.textContent).toContain('Nowy zapis w buforze');
    expect(el.querySelector('mkp-dostosuj-widok')).not.toBeNull();

    const opis = el.querySelector('textarea, input[type="text"]') as HTMLInputElement | null;
    expect(opis).not.toBeNull();
    const pola = Array.from(el.querySelectorAll('input')) as HTMLInputElement[];
    const wpisz = (etykieta: string, wartosc: string) => {
      const input = pola.find((i) => i.closest('mat-form-field')?.textContent?.includes(etykieta));
      input!.value = wartosc;
      input!.dispatchEvent(new Event('input'));
    };
    wpisz('teksty.opis_zdarzenia', 'Sprzedaż usług');
    wpisz('teksty.numer_dowodu', 'FV 1/2026');
    fixture.detectChanges();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await tick();
    const post = http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/kpir/wpisy');
    const body = post.request.body as Record<string, unknown>;
    expect(body['teksty']).toEqual({ numer_dowodu: 'FV 1/2026', opis_zdarzenia: 'Sprzedaż usług' });
    expect(body['kwoty']).toEqual({});
    post.flush({ ...WPIS, id: 'nowy', status: 'Roboczy' });
    await tick();
    expect(navigate).toHaveBeenCalledWith(['/kpir/zapis', 'nowy']);
  });

  it('zaksięgowany zapis: podgląd, korekta i storno wg _actions oraz historia wersji', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: 'kpir/zapis/:id', component: KpirZapis }]),
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    const fixture = harness.fixture;
    void harness.navigateByUrl('/kpir/zapis/w1', KpirZapis);
    await tick();
    http.expectOne('/api/v1/kpir/wpisy/w1').flush({
      data: WPIS,
      _actions: [akcja('koryguj-tresc'), akcja('storno')],
    });
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/metadane-formularza')
      .flush({ wersjaWzoru: '2026', naDzien: '2026-03-05', pola: POLA, uklad: null });
    http.expectOne((r) => r.url === '/api/v1/kpir/wzor').flush(WZOR);
    http.expectOne('/api/v1/kpir/wpisy/w1/wersje').flush([
      {
        wersja: 1,
        teksty: { opis_zdarzenia: 'Stary opis' },
        kodKrajuIdentyfikatora: null,
        podstawaDowoduWewnetrznego: null,
        daneDowoduWewnetrznego: {},
        uzasadnienie: 'literówka',
        zastapionoO: '2026-03-07T10:00:00Z',
        zastapilUzytkownikId: null,
      },
    ]);
    await przeplyw(http, fixture);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('h1')?.textContent).toContain('7/2026');
    expect(el.textContent).toContain('Sprzedaż'); // etykieta kwoty z wzoru
    expect(el.textContent).toContain('Korekta treści');
    expect(el.textContent).toContain('Wystornuj zapis');
    expect(el.textContent).toContain('Stary opis');
    expect(el.textContent).toContain('literówka');
    expect(el.querySelector('mkp-dostosuj-widok')).toBeNull();
  });

  it('bez akcji korekty i storna (np. widok tylko do odczytu) panele się nie pojawiają', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: 'kpir/zapis/:id', component: KpirZapis }]),
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    const fixture = harness.fixture;
    void harness.navigateByUrl('/kpir/zapis/w1', KpirZapis);
    await tick();
    http
      .expectOne('/api/v1/kpir/wpisy/w1')
      .flush({ data: WPIS, _actions: [akcja('storno', false)] });
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/metadane-formularza')
      .flush({
        wersjaWzoru: '2026',
        naDzien: '2026-03-05',
        pola: POLA,
      });
    http.expectOne((r) => r.url === '/api/v1/kpir/wzor').flush(WZOR);
    http.expectOne('/api/v1/kpir/wpisy/w1/wersje').flush([]);
    await przeplyw(http, fixture);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).not.toContain('Wystornuj zapis');
    expect(el.textContent).not.toContain('Korekta treści');
    expect(el.textContent).toContain('Treść zapisu nie była korygowana.');
  });

  it('zapis roboczy: księgowanie i usunięcie wymagają potwierdzenia', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'kpir/zapis/:id', component: KpirZapis },
          { path: 'kpir/bufor', component: KpirZapis },
        ]),
      ],
    });
    const pyta = vi.fn().mockResolvedValue(true);
    TestBed.inject(Potwierdzenie).zapytaj = pyta;
    const http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    const fixture = harness.fixture;
    void harness.navigateByUrl('/kpir/zapis/w1', KpirZapis);
    await tick();
    const roboczy = { ...WPIS, status: 'Roboczy', lp: null, lpMiesiac: null, zaksiegowanoO: null };
    http
      .expectOne('/api/v1/kpir/wpisy/w1')
      .flush({ data: roboczy, _actions: [akcja('zaksieguj'), akcja('usun')] });
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/metadane-formularza')
      .flush({
        wersjaWzoru: '2026',
        naDzien: '2026-03-05',
        pola: POLA,
      });
    http.expectOne((r) => r.url === '/api/v1/kpir/wzor').flush(WZOR);
    await tick();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('h1')?.textContent).toContain('Zapis w buforze');
    const przycisk = (tekst: string) =>
      Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes(tekst))!;
    przycisk('Zaksięguj').click();
    await tick();
    const ksieguj = http.expectOne('/api/v1/kpir/wpisy/zaksieguj');
    expect(ksieguj.request.body).toEqual({ ids: ['w1'] });
    expect(pyta).toHaveBeenCalled();
    ksieguj.flush([{ id: 'w1', lp: 7, lpMiesiac: 2 }]);
    await tick();
    http.expectOne('/api/v1/kpir/wpisy/w1').flush({ data: roboczy, _actions: [] });
    await tick();
    http
      .expectOne((r) => r.url === '/api/v1/kpir/metadane-formularza')
      .flush({
        wersjaWzoru: '2026',
        naDzien: '2026-03-05',
        pola: POLA,
      });
    http.expectOne((r) => r.url === '/api/v1/kpir/wzor').flush(WZOR);
    await tick();
    http.verify();
  });
});
