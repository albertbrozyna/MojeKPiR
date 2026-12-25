import { TestBed } from '@angular/core/testing';
import { WynikRaportu } from '../../core/raporty/raporty.service';
import { widoczneWiersze } from './format-raportu';
import { daneWykresu, osWartosci } from './wykres-raportu';
import { WynikRaportuWidok } from './wynik-raportu';

const WYNIK: WynikRaportu = {
  kod: 'x',
  nazwa: 'Miesiące',
  kolumny: [
    { klucz: 'miesiac', etykieta: 'Miesiąc', typ: 'text' },
    { klucz: 'przychody', etykieta: 'Przychody', typ: 'money' },
    { klucz: 'wynik', etykieta: 'Wynik', typ: 'money' },
  ],
  wiersze: [
    ['2026-01', 1000, -200],
    ['2026-02', 200, 50],
    ['2026-03', null, 0],
  ],
  obcieto: false,
  podsumowanie: [null, 1200, -150],
  wykres: { kategorie: ['miesiac'], serie: ['przychody', 'wynik'] },
};

describe('wynik raportu', () => {
  const start = async () => {
    const fixture = TestBed.createComponent(WynikRaportuWidok);
    fixture.componentRef.setInput('wynik', WYNIK);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      el,
      pierwsza: () =>
        Array.from(el.querySelectorAll('tbody tr')).map((r) =>
          r.querySelector('td')?.textContent?.trim(),
        ),
    };
  };

  it('sortuje po kliknięciu nagłówka: rosnąco, malejąco, kolejność raportu; puste na końcu', async () => {
    const { fixture, el, pierwsza } = await start();
    const naglowek = el.querySelectorAll<HTMLButtonElement>('th button')[1]!;
    naglowek.click();
    await fixture.whenStable();
    expect(pierwsza()).toEqual(['2026-02', '2026-01', '2026-03']);
    expect(naglowek.closest('th')?.getAttribute('aria-sort')).toBe('ascending');
    naglowek.click();
    await fixture.whenStable();
    expect(pierwsza()).toEqual(['2026-01', '2026-02', '2026-03']);
    naglowek.click();
    await fixture.whenStable();
    expect(naglowek.closest('th')?.hasAttribute('aria-sort')).toBe(false);
  });

  it('filtr zawęża wiersze, a sumy zostają z serwera', async () => {
    const { fixture, el, pierwsza } = await start();
    const filtr = el.querySelector('input[type="search"]') as HTMLInputElement;
    filtr.value = '1 000,00';
    filtr.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(pierwsza()).toEqual(['2026-01']);
    expect(el.textContent).toContain('Sumy i eksport obejmują');
    expect(el.querySelector('tfoot')?.textContent?.replace(/\s/g, ' ')).toContain('1 200,00');
  });

  it('wykres ma opis dla czytnika, legendę i daje się ukryć', async () => {
    const { fixture, el } = await start();
    expect(el.querySelector('[role="img"]')?.getAttribute('aria-label')).toContain('Przychody');
    expect(el.querySelectorAll('.legenda li')).toHaveLength(2);
    expect(el.querySelectorAll('.slupek')).toHaveLength(6);
    (el.querySelector('button[aria-expanded]') as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(el.querySelector('mkp-wykres-raportu')).toBeNull();
  });
});

describe('dane wyniku i wykresu', () => {
  it('sortowanie nie zmienia danych wejściowych, teksty po polsku i liczbowo', () => {
    const kolumny = [WYNIK.kolumny[0]!];
    const wiersze = [['Zebra'], ['Łąka'], ['FV/10'], ['FV/9'], ['Lato']];
    const wynik = widoczneWiersze(kolumny, wiersze, '', { kolumna: 0, malejaco: false });
    expect(wynik.flat()).toEqual(['FV/9', 'FV/10', 'Lato', 'Łąka', 'Zebra']);
    expect(wiersze[0]).toEqual(['Zebra']);
  });

  it('oś obejmuje zero, wartości ujemne i ma okrągłe podziałki', () => {
    expect(osWartosci(0, 950)).toEqual([0, 500, 1000]);
    expect(osWartosci(-200, 1000)).toEqual([-500, 0, 500, 1000]);
    expect(osWartosci(0, 0.3)).toEqual([0, 0.1, 0.2, 0.3]);
  });

  it('brak wykresu bez podpowiedzi, przy jednej kategorii i samych zerach', () => {
    expect(daneWykresu({ ...WYNIK, wykres: null })).toBeNull();
    expect(daneWykresu({ ...WYNIK, wiersze: WYNIK.wiersze.slice(0, 1) })).toBeNull();
    expect(
      daneWykresu({
        ...WYNIK,
        wiersze: [
          ['a', 0, 0],
          ['b', null, 0],
        ],
      }),
    ).toBeNull();
    const dlugi = Array.from({ length: 40 }, (_, i) => [`k${i}`, i, 0]);
    expect(daneWykresu({ ...WYNIK, wiersze: dlugi })?.pominieteKategorie).toBe(4);
  });
});
