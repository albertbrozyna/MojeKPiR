import { TestBed } from '@angular/core/testing';
import { WygladService } from './wyglad.service';

describe('WygladService', () => {
  const html = document.documentElement;

  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('domyślnie bierze tryb z systemu i niczego nie zapisuje', () => {
    TestBed.inject(WygladService);
    expect(html.dataset['tryb']).toBe('systemowy');
    expect(html.dataset['paleta']).toBe('las');
    expect(localStorage.length).toBe(0);
  });

  it('zapamiętuje wybór', () => {
    TestBed.inject(WygladService).ustaw({ tryb: 'ciemny', paleta: 'granat' });
    expect(html.dataset['tryb']).toBe('ciemny');

    TestBed.resetTestingModule();
    const nowy = TestBed.inject(WygladService);
    expect([nowy.tryb(), nowy.paleta()]).toEqual(['ciemny', 'granat']);
  });

  it('ignoruje uszkodzony albo nieznany zapis', () => {
    localStorage.setItem('mkp.wyglad', '{"tryb":"tęczowy","paleta":3}');
    expect(TestBed.inject(WygladService).tryb()).toBe('systemowy');
    TestBed.resetTestingModule();
    localStorage.setItem('mkp.wyglad', '{');
    expect(TestBed.inject(WygladService).paleta()).toBe('las');
  });
});
