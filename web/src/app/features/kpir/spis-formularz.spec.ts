import { HttpErrorResponse } from '@angular/common/http';
import { MetadanePola } from '../../core/ui-engine/models';
import {
  daneSpisu,
  etykietaStatusuSpisu,
  rozdzielBledy,
  tylkoDoOdczytu,
  wartosciNowegoSpisu,
} from './spis-formularz';

const przyczyna = (kody: string[]): MetadanePola =>
  ({
    name: 'przyczyna',
    type: 'enum',
    editable: true,
    options: kody.map((k) => ({ value: k, label: k })),
  }) as MetadanePola;

describe('formularz spisu z natury (metadane)', () => {
  it('nowy spis: domyślna przyczyna tylko gdy jest w słowniku reguł, pomniejszenia 0', () => {
    expect(wartosciNowegoSpisu('2026-12-31', [przyczyna(['koniec_roku'])])).toMatchObject({
      przyczyna: 'koniec_roku',
      dataSpisu: '2026-12-31',
      pomniejszenieArt22p: '0',
    });
    expect(wartosciNowegoSpisu('2026-12-31', [przyczyna(['spis_miesieczny'])])['przyczyna']).toBe(
      '',
    );
  });

  it('payload: puste pomniejszenia → 0, pozycje z formularzy pozycji', () => {
    const d = daneSpisu(
      { przyczyna: 'koniec_roku', pomniejszenieArt22p: null, pomniejszenieNieuregulowane: '5' },
      [{ opis: 'Śruby', ilosc: 2 }],
    );
    expect(d).toMatchObject({
      pomniejszenieArt22p: '0',
      pomniejszenieNieuregulowane: '5',
      pozycje: [{ opis: 'Śruby', ilosc: 2 }],
    });
  });

  it('błędy serwera: pozycje[i].pole trafiają do formularza pozycji, reszta do nagłówka', () => {
    const err = new HttpErrorResponse({
      status: 400,
      error: {
        title: 'Błąd walidacji',
        errors: {
          dataSpisu: ['Zła data'],
          'Pozycje[1].Ilosc': ['Ilość dodatnia'],
          'pozycje[0].nieznane': ['Coś'],
        },
      },
    });
    const b = rozdzielBledy(err, ['dataSpisu', 'wlasciciel'], ['opis', 'ilosc']);
    expect(b.naglowek.bledyPol['dataSpisu']).toEqual(['Zła data']);
    expect(b.naglowek.bledyOgolne).toEqual([]);
    expect(b.pozycje[1]?.bledyPol['ilosc']).toEqual(['Ilość dodatnia']);
    expect(b.pozycje[0]?.bledyOgolne).toEqual(['Coś']);
  });

  it('tylko do odczytu i etykieta statusu', () => {
    expect(tylkoDoOdczytu([przyczyna([])])[0]?.editable).toBe(false);
    expect(etykietaStatusuSpisu('Zatwierdzony')).toBe('Zatwierdzony');
    expect(etykietaStatusuSpisu('Roboczy')).toBe('Roboczy');
  });
});
