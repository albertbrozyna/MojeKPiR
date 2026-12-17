import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Dodatki } from './dodatki';

describe('Dodatki (ekran administratora instancji)', () => {
  async function start() {
    TestBed.configureTestingModule({
      imports: [Dodatki],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Dodatki);
    fixture.detectChanges();
    return { http, fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('pokazuje dodatki ze stanem, powodem pominięcia, uprawnieniami i ekranami', async () => {
    const { http, fixture, el } = await start();
    http.expectOne('/api/v1/dodatki').flush({
      wersjaKontraktu: '1.1',
      dodatki: [
        {
          katalog: 'notatki',
          id: 'mojekpir.notatki',
          nazwa: 'Notatki',
          wersja: '1.0.0',
          kontraktMin: '1.1',
          kontraktMax: null,
          zaladowany: true,
          powodPominiecia: null,
          uprawnienia: ['notatki.odczyt', 'notatki.edytuj'],
          sha256: 'ABCDEF0123456789',
          sha256WManifescie: true,
          ekrany: [
            {
              ekran: 'lista',
              rodzaj: 'lista',
              tytul: 'notatki.tytul_listy',
              uprawnienie: 'notatki.odczyt',
              uprawnienieZapisu: null,
              sciezka: '/dodatki/mojekpir.notatki/lista',
            },
          ],
        },
        {
          katalog: 'obcy',
          id: 'obcy.dodatek',
          nazwa: 'Obcy',
          wersja: '2.0.0',
          kontraktMin: '1.0',
          kontraktMax: null,
          zaladowany: false,
          powodPominiecia: 'brak na liście Plugins:Allowed',
          uprawnienia: [],
          sha256: null,
          sha256WManifescie: false,
          ekrany: [],
        },
      ],
      odrzuconeEkrany: [
        { dodatek: 'mojekpir.notatki', ekran: 'zly', powod: 'duplikat identyfikatora ekranu' },
      ],
    });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).toContain('1.1');
    expect(el.textContent).toContain('mojekpir.notatki');
    expect(el.textContent).toContain('Załadowany');
    expect(el.textContent).toContain('brak na liście Plugins:Allowed');
    expect(el.textContent).toContain('notatki.odczyt, notatki.edytuj');
    expect(el.textContent).toContain('ABCDEF012345…');
    expect(el.textContent).toContain('duplikat identyfikatora ekranu');
    http.verify();
  });

  it('dla użytkownika bez uprawnień administratora instancji pokazuje komunikat', async () => {
    const { http, fixture, el } = await start();
    http
      .expectOne('/api/v1/dodatki')
      .flush({ title: 'Forbidden' }, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).toContain('tylko dla administratora instancji');
  });
});
