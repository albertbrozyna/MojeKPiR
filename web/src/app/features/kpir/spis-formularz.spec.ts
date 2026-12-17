import { MetodaWyceny } from '../../core/kpir/spisy.service';
import {
  bledyKlienta,
  doDanych,
  etykietaPrzyczyny,
  pustaPozycja,
  pustySpis,
  wymaganiaMetody,
} from './spis-formularz';

describe('formularz spisu z natury', () => {
  it('buduje payload: przecinek → kropka, puste → null, właściciel tylko dla towaru obcego', () => {
    const s = pustySpis('2026-12-31');
    s.pozycje = [
      {
        ...pustaPozycja(),
        opis: ' Śruby ',
        jednostkaMiary: 'szt',
        ilosc: '10,5',
        cena: '2,50',
        wlasciciel: 'Jan',
      },
      { ...pustaPozycja(), opis: 'Obce', ilosc: '1', obcy: true, wlasciciel: 'Jan' },
    ];
    s.pomniejszenieArt22p = '';
    const d = doDanych(s);
    expect(d.pozycje[0]).toMatchObject({
      opis: 'Śruby',
      ilosc: '10.5',
      cena: '2.50',
      wlasciciel: null,
      cenaZakupu: null,
    });
    expect(d.pozycje[1]?.wlasciciel).toBe('Jan');
    expect(d.pomniejszenieArt22p).toBe('0');
    expect(d.wlasciciel).toBeNull();
  });

  it('walidacja klienta wskazuje brak opisu, złą ilość i nieliczbowe kwoty', () => {
    const s = pustySpis('2026-12-31');
    expect(bledyKlienta(s).length).toBe(2);
    s.pozycje = [{ ...pustaPozycja(), opis: 'x', ilosc: '2', cena: 'abc' }];
    expect(bledyKlienta(s)).toHaveLength(1);
    s.pozycje = [{ ...pustaPozycja(), opis: 'x', ilosc: '2', cena: '1,5' }];
    expect(bledyKlienta(s)).toHaveLength(0);
    s.pozycje = [];
    expect(bledyKlienta(s)).toHaveLength(1);
  });

  it('wymagania metody wyceny wynikają ze słownika', () => {
    const metody = [
      {
        kod: 'koszt_wytworzenia',
        etykieta: 'x',
        jednostka: '',
        wymagaCenyZakupu: false,
        wymagaKosztuMaterialow: true,
        stosujWskaznikKosztowUbocznych: false,
      },
    ] as MetodaWyceny[];
    expect(wymaganiaMetody(metody, 'koszt_wytworzenia')).toEqual({
      cenaZakupu: false,
      kosztMaterialow: true,
    });
    expect(wymaganiaMetody(metody, 'inna').kosztMaterialow).toBe(false);
  });

  it('etykieta przyczyny z fallbackiem na kod', () => {
    expect(etykietaPrzyczyny('koniec_roku')).toContain('koniec roku');
    expect(etykietaPrzyczyny('nowy_kod')).toBe('nowy_kod');
  });
});
