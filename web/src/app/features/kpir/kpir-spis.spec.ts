import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { MetadanePola, TypPola } from '../../core/ui-engine/models';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { KpirSpis } from './kpir-spis';

const tick = () => new Promise<void>((r) => setTimeout(r));

function pole(name: string, type: TypPola, reszta: Partial<MetadanePola> = {}): MetadanePola {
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

const META = {
  naDzien: '2026-12-31',
  pola: [
    pole('przyczyna', 'enum', {
      required: true,
      options: [{ value: 'koniec_roku', label: 'Na koniec roku podatkowego' }],
    }),
    pole('dataSpisu', 'date', { required: true }),
    pole('pomniejszenieArt22p', 'money'),
  ],
  uklad: null,
  polaPozycji: [pole('opis', 'text', { required: true }), pole('ilosc', 'decimal')],
  ukladPozycji: null,
};

const SPIS = {
  id: 's1',
  przyczyna: 'koniec_roku',
  przyczynaEtykieta: 'Na koniec roku podatkowego',
  dataSpisu: '2026-12-31',
  rok: 2026,
  wlasciciel: 'Jan',
  status: 'Roboczy',
  pozycje: [{ lp: 1, opis: 'Śruby', ilosc: '2', obcy: false, pozaZakladem: false }],
  wskaznikKosztowUbocznychProc: null,
  wartoscPozycji: '10.00',
  pomniejszenieArt22p: '0',
  pomniejszenieNieuregulowane: '0',
  wartoscSpisu: '10.00',
  uwagi: null,
  dataZakonczenia: null,
  dataWyceny: null,
  terminWyceny: null,
  wpisKpirId: null,
  klauzula: 'Spis zakończono na pozycji 1.',
};

const akcja = (id: string, label: string, method = 'POST', enabled = true) => ({
  id,
  label,
  method,
  href: `/api/v1/kpir/spisy/s1/${id}`,
  enabled,
  disabledReason: enabled ? null : 'Powód',
});

function utworz(id: string | null) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}) } },
      },
    ],
  });
  const http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(KpirSpis);
  return { http, fixture, el: fixture.nativeElement as HTMLElement };
}

/** Pola pozycji w kolejności metadanych: 0 — opis, 1 — ilość. */
const polePozycji = (el: HTMLElement, nr: number) =>
  el.querySelectorAll<HTMLInputElement>('section.pozycja input')[nr];

function wpisz(el: HTMLElement, nr: number, wartosc: string): void {
  const input = polePozycji(el, nr)!;
  input.value = wartosc;
  input.dispatchEvent(new Event('input'));
}

const przycisk = (el: HTMLElement, tekst: string) =>
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === tekst);

describe('KpirSpis (formularz z metadanych)', () => {
  it('nowy spis: nagłówek i pozycja z metadanych, zapis wysyła payload z pozycjami', async () => {
    const { http, fixture, el } = utworz(null);
    const nawiguj = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.detectChanges();
    http.expectOne((r) => r.url === '/api/v1/kpir/spisy/metadane-formularza').flush(META);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Dostosuj widok');
    expect(el.textContent).toContain('Pozycja 1');

    wpisz(el, 0, 'Śruby');
    wpisz(el, 1, '2,5');
    fixture.detectChanges();
    przycisk(el, 'Zapisz')!.click();
    await tick();
    const req = http.expectOne((r) => r.method === 'POST' && r.url === '/api/v1/kpir/spisy');
    expect(req.request.body).toMatchObject({
      przyczyna: 'koniec_roku',
      pomniejszenieArt22p: '0',
      pomniejszenieNieuregulowane: '0',
      pozycje: [{ opis: 'Śruby', ilosc: '2.5' }],
    });
    req.flush({ ...SPIS, id: 'n1' });
    await tick();
    expect(nawiguj).toHaveBeenCalledWith(['/kpir/spisy', 'n1']);
  });

  it('pusta pozycja blokuje zapis (walidacja z metadanych)', async () => {
    const { http, fixture, el } = utworz(null);
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/metadane-formularza')).flush(META);
    await tick();
    fixture.detectChanges();
    przycisk(el, 'Zapisz')!.click();
    await tick();
    fixture.detectChanges();
    http.expectNone((r) => r.method === 'POST');
    expect(el.textContent).toContain('Popraw zaznaczone pola.');
  });

  it('istniejący spis: przyciski z _actions, zatwierdzenie z datami, akcja spoza ekranu w pasku akcji', async () => {
    const { http, fixture, el } = utworz('s1');
    TestBed.inject(Potwierdzenie).zapytaj = vi.fn().mockResolvedValue(true);
    fixture.detectChanges();
    http.expectOne('/api/v1/kpir/spisy/s1/akcje').flush({
      data: SPIS,
      _actions: [
        akcja('edytuj', 'Edytuj', 'PUT'),
        akcja('zatwierdz', 'Zatwierdź'),
        akcja('usun', 'Usuń', 'DELETE'),
        akcja('webhook', 'Wyślij do biura'),
      ],
    });
    await tick();
    http
      .expectOne(
        (r) => r.url.endsWith('/metadane-formularza') && r.params.get('naDzien') === '2026-12-31',
      )
      .flush(META);
    await tick();
    fixture.detectChanges();
    expect(polePozycji(el, 0)?.value).toBe('Śruby');
    expect(przycisk(el, 'Wyślij do biura')).toBeTruthy();
    expect(przycisk(el, 'Zapisz')).toBeTruthy();

    przycisk(el, 'Zatwierdź')!.click();
    await tick();
    fixture.detectChanges();
    przycisk(el, 'Zatwierdź spis')!.click();
    await tick();
    const req = http.expectOne((r) => r.url === '/api/v1/kpir/spisy/s1/zatwierdz');
    expect(req.request.body.dataZakonczenia).toBeTruthy();
    req.flush({ ...SPIS, status: 'Zatwierdzony' });
    await tick();
    http.expectOne('/api/v1/kpir/spisy/s1/akcje').flush({
      data: { ...SPIS, status: 'Zatwierdzony' },
      _actions: [akcja('otworz', 'Otwórz do zmian'), akcja('wpisz-do-ksiegi', 'Wpisz do księgi')],
    });
    await tick();
    http.expectOne((r) => r.url.endsWith('/metadane-formularza')).flush(META);
    await tick();
    fixture.detectChanges();
    expect(el.textContent).toContain('Spis zatwierdzony.');
    expect(przycisk(el, 'Zapisz')).toBeUndefined();
    expect(przycisk(el, 'Wpisz do księgi')).toBeTruthy();
    expect(polePozycji(el, 0)?.disabled).toBe(true);
  });
});
