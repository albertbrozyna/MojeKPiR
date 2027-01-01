import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SessionService } from '../../core/auth/session.service';
import { Start } from './start';

const ADRES = '/api/v1/me/pulpit';
const KARTA = {
  kod: 'terminy',
  tytul: 'Najbliższe terminy',
  rodzaj: 'lista',
  podsumowanie: null,
  pozycje: [],
  pusto: null,
  link: null,
  tekstLinku: null,
  blad: false,
};
const MODULY = { ...KARTA, kod: 'moduly', tytul: 'Moduły', rodzaj: 'moduly' };

describe('Start', () => {
  function utworz(aktywna: { id: string; nazwa: string } | null = { id: 'f1', nazwa: 'ACME' }) {
    const sesja = {
      kontekst: signal({ firms: aktywna ? [aktywna] : [], activeFirm: aktywna, mfaEnabled: true }),
      menu: signal([
        {
          kod: 'faktury',
          etykieta: 'Faktury',
          sciezka: '/faktury',
          ikona: null,
          wymaganeUprawnienie: null,
          kolejnosc: 1,
          grupa: 'Dokumenty',
        },
      ]),
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: SessionService, useValue: sesja },
      ],
    });
    const f = TestBed.createComponent(Start);
    f.detectChanges();
    return {
      el: f.nativeElement as HTMLElement,
      http: TestBed.inject(HttpTestingController),
      odswiez: async () => {
        await f.whenStable();
        f.detectChanges();
      },
    };
  }

  it('rysuje karty w kolejności z serwera', async () => {
    const { el, http, odswiez } = utworz();
    http.expectOne(ADRES).flush([
      MODULY,
      {
        ...KARTA,
        kod: 'naleznosci',
        tytul: 'Należności',
        podsumowanie: 'Dokumentów: 1',
        pozycje: [
          {
            tekst: 'FV/1 — ACME',
            data: '2026-12-01',
            kwota: '1230.00',
            waluta: 'EUR',
            link: '/rozrachunki/1',
            pilne: true,
          },
        ],
        link: '/rozrachunki',
        tekstLinku: 'Wszystkie',
      },
      { ...KARTA, pusto: 'Nic do zrobienia.' },
      { ...KARTA, kod: 'zepsuta', tytul: 'Z dodatku', blad: true },
    ]);
    await odswiez();
    const naglowki = [...el.querySelectorAll('h2')].map((h) => h.textContent.trim());
    expect(naglowki).toEqual(['Dokumenty', 'Należności', 'Najbliższe terminy', 'Z dodatku']);
    const karta = el.querySelector('[data-karta="naleznosci"]');
    expect(karta?.textContent).toContain('1\u00a0230,00\u00a0EUR');
    expect(karta?.querySelector('time')?.classList).toContain('pilne');
    expect(el.querySelector('[data-karta="terminy"]')?.textContent).toContain('Nic do zrobienia.');
    expect(el.querySelector('[data-karta="zepsuta"] [role="alert"]')).not.toBeNull();
    expect(el.querySelector('mkp-dostosuj-widok')).not.toBeNull();
  });

  it('bez firmy nie pyta o karty, a błąd zostawia skróty do modułów', async () => {
    const bez = utworz(null);
    bez.http.expectNone(ADRES);
    await bez.odswiez();
    expect(bez.el.textContent).toContain('Utwórz firmę');
    expect(bez.el.textContent).toContain('Faktury');
    expect(bez.el.querySelector('mkp-dostosuj-widok')).toBeNull();

    TestBed.resetTestingModule();
    const blad = utworz();
    blad.http.expectOne(ADRES).flush(null, { status: 500, statusText: 'x' });
    await blad.odswiez();
    expect(blad.el.querySelector('[role="alert"]')).not.toBeNull();
    expect(blad.el.textContent).toContain('Faktury');
  });
});
