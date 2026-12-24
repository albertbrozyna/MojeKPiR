import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { MetadanePola } from '../../core/ui-engine/models';
import { FakturaEkran } from './faktura';
import { PropozycjaZKatalogu, komunikatWyboru, wartosciZKatalogu } from './wybor-z-katalogu';

function pole(name: string, type: MetadanePola['type'] = 'text'): MetadanePola {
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
  };
}

const LAPTOP: PropozycjaZKatalogu = {
  pozycjaKataloguId: 'k1',
  kod: 'LAP',
  nazwa: 'Laptop',
  jednostka: 'szt.',
  cenaJednostkowa: '122.99',
  stawkaVat: '23',
  stawkaRyczaltu: null,
  pkwiu: null,
  cn: '84713000',
  cenaNetto: '99.99',
  waluta: 'PLN',
  brakCeny: null,
};

describe('Faktura — pozycje z katalogu', () => {
  async function utworz(katalog: { wybor: boolean; zapis: boolean } | undefined) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { paramMap: { get: () => null }, queryParamMap: { get: () => null } },
            paramMap: of({ get: () => null }),
          },
        },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(FakturaEkran);
    fixture.detectChanges();
    http
      .expectOne((r) => r.url === '/api/v1/faktury/metadane-formularza')
      .flush({
        pola: [pole('dataSprzedazy', 'date'), pole('metodaLiczenia'), pole('waluta')],
        polaPozycji: [
          pole('nazwa'),
          pole('jednostka'),
          pole('ilosc', 'decimal'),
          pole('cenaJednostkowa', 'decimal'),
          pole('stawkaVat'),
          pole('cn'),
        ],
        katalog,
      });
    const el = fixture.nativeElement as HTMLElement;
    const odswiez = async () => {
      await fixture.whenStable();
      fixture.detectChanges();
    };
    await odswiez();
    const przycisk = (nazwa: string) =>
      Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === nazwa);
    const wartosc = (nr: number) =>
      Array.from(
        el.querySelectorAll<HTMLInputElement>('section.pozycja mkp-dynamic-form input'),
      ).map((i) => i.value)[nr];
    return { http, el, odswiez, przycisk, wartosc };
  }

  const naFakture = (r: { url: string }) => r.url === '/api/v1/katalog/na-fakture';

  it('bez uprawnienia do katalogu zostaje samo wypełnianie ręczne', async () => {
    const { http, el, przycisk } = await utworz({ wybor: false, zapis: false });
    expect(el.querySelector('mkp-wybor-z-katalogu')).toBeNull();
    expect(przycisk('Zapisz pozycję w katalogu')).toBeUndefined();
    przycisk('Zapisz szkic')!.click();
    const z = http.expectOne('/api/v1/faktury');
    expect(z.request.body.pozycje[0]).toEqual(
      expect.objectContaining({ ilosc: '1', pozycjaKataloguId: null }),
    );
  });

  it('wybór uzupełnia pola bez ilości, zapamiętuje powiązanie i pozwala je odłączyć', async () => {
    const { http, el, odswiez, przycisk, wartosc } = await utworz({ wybor: true, zapis: true });
    const szukaj = el.querySelector<HTMLInputElement>('mkp-wybor-z-katalogu input')!;
    szukaj.dispatchEvent(new Event('focusin'));
    szukaj.dispatchEvent(new Event('focus'));
    const z = http.expectOne(naFakture);
    expect(z.request.params.has('q')).toBe(false);
    expect(z.request.params.get('metodaLiczenia')).toBe('OdNetto');
    expect(z.request.params.get('waluta')).toBe('PLN');
    expect(z.request.params.get('naDzien')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    z.flush([LAPTOP]);
    await odswiez();
    const opcja = document.querySelector<HTMLElement>('mat-option')!;
    expect(opcja.textContent).toContain('122,99');
    opcja.click();
    await odswiez();

    expect([0, 1, 2, 3, 4, 5].map(wartosc)).toEqual([
      'Laptop',
      'szt.',
      '1',
      '122.99',
      '23',
      '84713000',
    ]);
    expect(el.querySelector('mkp-wybor-z-katalogu [role=status]')?.textContent).toContain('Laptop');
    expect(el.querySelector('a[href="/katalog/k1"]')).not.toBeNull();
    przycisk('Przelicz')!.click();
    const p = http.expectOne((r) => r.url === '/api/v1/faktury/przelicz');
    expect(p.request.body.pozycje[0].pozycjaKataloguId).toBe('k1');
    p.flush(null);
    await odswiez();

    przycisk('Odłącz od katalogu')!.click();
    await odswiez();
    expect(wartosc(0)).toBe('Laptop');
    przycisk('Przelicz')!.click();
    expect(
      http.expectOne((r) => r.url === '/api/v1/faktury/przelicz').request.body.pozycje[0]
        .pozycjaKataloguId,
    ).toBeNull();
  });

  it('szukanie: jeden znak nie pyta serwera, brak wyników i błąd mają komunikat', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    try {
      const { http, el } = await utworz({ wybor: true, zapis: false });
      const szukaj = el.querySelector<HTMLInputElement>('mkp-wybor-z-katalogu input')!;
      const stan = async () => {
        await Promise.resolve();
        await Promise.resolve();
        TestBed.tick();
        return el.querySelector('mkp-wybor-z-katalogu [role=status]')?.textContent;
      };
      const wpisz = (t: string) => {
        szukaj.value = t;
        szukaj.dispatchEvent(new Event('input'));
        vi.advanceTimersByTime(300);
      };
      wpisz('l');
      http.expectNone(naFakture);
      wpisz('lap');
      const z = http.expectOne(naFakture);
      expect(z.request.params.get('q')).toBe('lap');
      z.flush([]);
      expect(await stan()).toContain('Brak pozycji');
      wpisz('lapt');
      http.expectOne(naFakture).flush(null, { status: 503, statusText: 'x' });
      expect(await stan()).toContain('ręcznie');
    } finally {
      vi.useRealTimers();
    }
  });

  it('zapis pozycji w katalogu: szkic z serwera, błąd, ponowny zapis i powiązanie', async () => {
    const { http, el, odswiez, przycisk } = await utworz({ wybor: true, zapis: true });
    przycisk('Zapisz pozycję w katalogu')!.click();
    await odswiez();
    http
      .expectOne('/api/v1/katalog/metadane-formularza')
      .flush({ pola: [pole('kod'), pole('nazwa')] });
    const szkic = http.expectOne('/api/v1/katalog/z-pozycji-faktury');
    expect(szkic.request.body).toEqual(
      expect.objectContaining({ metodaLiczenia: 'OdNetto', waluta: 'PLN' }),
    );
    szkic.flush({ kod: 'LAP', nazwa: 'Laptop' });
    await odswiez();
    await odswiez();

    przycisk('Zapisz w katalogu')!.click();
    const pierwszy = http.expectOne('/api/v1/katalog');
    expect(pierwszy.request.body).toEqual({ kod: 'LAP', nazwa: 'Laptop' });
    pierwszy.flush(
      { title: 'Błąd', errors: { kod: ['Kod zajęty.'] } },
      { status: 400, statusText: 'x' },
    );
    await odswiez();
    expect(el.querySelector('mkp-zapis-do-katalogu')?.textContent).toContain('Kod zajęty.');

    const kod = el.querySelector<HTMLInputElement>('mkp-zapis-do-katalogu input')!;
    kod.value = 'LAP-2';
    kod.dispatchEvent(new Event('input'));
    await odswiez();
    przycisk('Zapisz w katalogu')!.click();
    const drugi = http.expectOne('/api/v1/katalog');
    expect(drugi.request.headers.get('Idempotency-Key')).not.toBe(
      pierwszy.request.headers.get('Idempotency-Key'),
    );
    drugi.flush({ id: 'k2' });
    await odswiez();
    expect(el.querySelector('mkp-zapis-do-katalogu')).toBeNull();
    expect(el.querySelector('a[href="/katalog/k2"]')).not.toBeNull();
    expect(el.textContent).toContain('Pozycja zapisana w katalogu.');
  });

  it('brak ceny ma wyjaśnienie, a puste dane katalogu czyszczą pole', () => {
    expect(komunikatWyboru({ ...LAPTOP, brakCeny: 'waluta', waluta: 'EUR' })).toContain('EUR');
    expect(komunikatWyboru({ ...LAPTOP, brakCeny: 'stawka' })).toContain('stawk');
    expect(wartosciZKatalogu({ ...LAPTOP, cenaJednostkowa: null })).toEqual(
      expect.objectContaining({ cenaJednostkowa: '', pkwiu: '' }),
    );
  });
});
