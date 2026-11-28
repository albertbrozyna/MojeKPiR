import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { SessionService } from './core/auth/session.service';
import { Kontekst } from './core/auth/models';

const kontekst: Kontekst = {
  contractVersion: '1',
  userId: 'u1',
  email: 'jan@example.com',
  emailConfirmed: true,
  channel: 'session',
  authenticationMethods: ['pwd'],
  authTime: null,
  activeFirm: { id: 'f1', nazwa: 'Firma A' },
  firms: [{ id: 'f1', nazwa: 'Firma A' }],
  mfaEnabled: false,
  mfaRequired: false,
  navigation: [
    {
      kod: 'b',
      etykieta: 'Role',
      sciezka: '/ustawienia/role',
      ikona: null,
      wymaganeUprawnienie: null,
      kolejnosc: 20,
      grupa: 'Ustawienia',
    },
    {
      kod: 'a',
      etykieta: 'Członkowie',
      sciezka: '/ustawienia/czlonkowie',
      ikona: null,
      wymaganeUprawnienie: null,
      kolejnosc: 10,
      grupa: 'Ustawienia',
    },
  ],
  features: {},
};

describe('App (shell)', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }),
  );

  it('bez sesji nie pokazuje menu', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('mat-toolbar')?.textContent).toContain('MojeKPiR');
    expect(el.querySelector('nav')).toBeNull();
    expect(el.querySelector('main#tresc')).toBeTruthy();
  });

  it('po załadowaniu kontekstu renderuje menu z serwera w kolejności', async () => {
    const sesja = TestBed.inject(SessionService);
    const http = TestBed.inject(HttpTestingController);
    const ladowanie = sesja.zaladuj();
    http.expectOne('/api/v1/me/kontekst').flush(kontekst);
    await ladowanie;

    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const linki = [...(fixture.nativeElement as HTMLElement).querySelectorAll('nav a')].map((a) =>
      a.textContent?.trim(),
    );
    expect(linki).toEqual(['Członkowie', 'Role']);
  });
});
