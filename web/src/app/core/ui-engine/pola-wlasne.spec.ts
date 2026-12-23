import { FormControl } from '@angular/forms';
import { splaszcz, walidatorPola, zbudujPayload } from './engine';
import { MetadanePola, TypPola } from './models';

function pole(nazwa: string, typ: TypPola, reszta: Partial<MetadanePola> = {}): MetadanePola {
  return {
    name: `polaWlasne.${nazwa}`,
    type: typ,
    label: nazwa,
    order: 1000,
    section: 'Pola własne',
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

const bledy = (p: MetadanePola, v: unknown) => walidatorPola(p, () => ({}))(new FormControl(v));

describe('pola własne w silniku UI', () => {
  it('integer: waliduje liczbę całkowitą i zakres, payload jako liczba', () => {
    const p = pole('sztuk', 'integer', { min: 1, max: 10 });
    expect(bledy(p, '2.5')).toHaveProperty('integer');
    expect(bledy(p, 'abc')).toHaveProperty('integer');
    expect(bledy(p, '0')).toHaveProperty('min');
    expect(bledy(p, '11')).toHaveProperty('max');
    expect(bledy(p, '5')).toBeNull();
    expect(zbudujPayload([p], { [p.name]: '5' })).toEqual({ polaWlasne: { sztuk: 5 } });
  });

  it('decimal: przecinek jako separator, payload jako tekst', () => {
    const p = pole('waga', 'decimal');
    expect(bledy(p, '1,5')).toBeNull();
    expect(zbudujPayload([p], { [p.name]: '1,5' })).toEqual({ polaWlasne: { waga: '1.5' } });
  });

  it('email i url: walidacja formatu', () => {
    const mail = pole('mail', 'email');
    const www = pole('www', 'url');
    expect(bledy(mail, 'a@b.pl')).toBeNull();
    expect(bledy(mail, 'a@b')).toHaveProperty('email');
    expect(bledy(www, 'https://example.com/x')).toBeNull();
    expect(bledy(www, 'ftp://example.com')).toHaveProperty('url');
    expect(bledy(www, 'nie url')).toHaveProperty('url');
  });

  it('money (pole własne): wartość złożona {kwota, waluta}, kwota z kropką', () => {
    const p = pole('limit', 'money', { options: [{ value: 'PLN', label: 'PLN' }] });
    expect(zbudujPayload([p], { [p.name]: { kwota: '12,50', waluta: 'pln' } })).toEqual({
      polaWlasne: { limit: { kwota: '12.50', waluta: 'PLN' } },
    });
    expect(zbudujPayload([p], { [p.name]: { kwota: '', waluta: 'PLN' } })).toEqual({
      polaWlasne: { limit: null },
    });
    expect(bledy(p, { kwota: 'x', waluta: 'PLN' })).toHaveProperty('number');
    expect(bledy(p, { kwota: '1', waluta: 'PL' })).toHaveProperty('waluta');
    expect(bledy(p, { kwota: '1', waluta: 'PLN' })).toBeNull();
  });

  it('money złożone: splaszcz ustawia domyślną walutę z opcji, a zwykłe money zostaje tekstem', () => {
    const p = pole('limit', 'money', { options: [{ value: 'EUR', label: 'EUR' }] });
    expect(splaszcz({}, [p])[p.name]).toEqual({ kwota: '', waluta: 'EUR' });
    expect(
      splaszcz({ polaWlasne: { limit: { kwota: '1.00', waluta: 'PLN' } } }, [p])[p.name],
    ).toEqual({
      kwota: '1.00',
      waluta: 'PLN',
    });
    const zwykle = { ...p, name: 'cena' };
    expect(zbudujPayload([zwykle], { cena: '3,20' })).toEqual({ cena: '3.20' });
  });

  it('multienum: tablica wartości, pusta = null (usunięcie)', () => {
    const p = pole('tagi', 'multienum');
    expect(zbudujPayload([p], { [p.name]: ['a', 'b'] })).toEqual({
      polaWlasne: { tagi: ['a', 'b'] },
    });
    expect(zbudujPayload([p], { [p.name]: [] })).toEqual({ polaWlasne: { tagi: null } });
    expect(splaszcz({ polaWlasne: { tagi: ['a'] } }, [p])[p.name]).toEqual(['a']);
    expect(splaszcz({}, [p])[p.name]).toEqual([]);
    const wymagane = pole('tagi', 'multienum', { required: true });
    expect(bledy(wymagane, [])).toHaveProperty('required');
  });

  it('kontener polaWlasne nie jest zwijany do null, gdy wszystkie wartości wyczyszczono', () => {
    const p = pole('nota', 'text');
    expect(zbudujPayload([p], { [p.name]: '' })).toEqual({ polaWlasne: { nota: null } });
  });

  it('lookup, date, boolean, text: wartości przechodzą jako tekst/bool', () => {
    expect(
      zbudujPayload(
        [pole('ref', 'lookup'), pole('dzien', 'date'), pole('ok', 'boolean'), pole('t', 'text')],
        {
          'polaWlasne.ref': 'g-1',
          'polaWlasne.dzien': '2026-01-02',
          'polaWlasne.ok': true,
          'polaWlasne.t': ' x ',
        },
      ),
    ).toEqual({ polaWlasne: { ref: 'g-1', dzien: '2026-01-02', ok: true, t: 'x' } });
  });
});
