import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { EkranDodatku } from '../../core/dodatki/dodatki.service';
import { MetadanePola } from '../../core/ui-engine/models';
import { EkranDodatkuStrona } from './ekran-dodatku';

const LISTA: EkranDodatku = {
  dodatek: 'mojekpir.notatki',
  ekran: 'lista',
  rodzaj: 'lista',
  tytul: 'Notatki',
  sciezka: '/dodatki/mojekpir.notatki/lista',
  daneUrl: '/api/v1/notatki',
  metadaneUrl: '/api/v1/dodatki/ekrany/mojekpir.notatki/lista/metadane-listy',
  zasobUkladu: 'dodatek.mojekpir.notatki.lista',
  ekranFormularza: 'formularz',
  ekranListy: null,
  mozeZapisywac: true,
};

const FORMULARZ: EkranDodatku = {
  ...LISTA,
  ekran: 'formularz',
  rodzaj: 'formularz',
  tytul: 'Notatka',
  sciezka: '/dodatki/mojekpir.notatki/formularz',
  metadaneUrl: '/api/v1/dodatki/ekrany/mojekpir.notatki/formularz/metadane-formularza',
  zasobUkladu: 'dodatek.mojekpir.notatki.formularz',
  ekranFormularza: null,
  ekranListy: 'lista',
};

function pole(name: string, reszta: Partial<MetadanePola> = {}): MetadanePola {
  return {
    name,
    type: 'text',
    label: name === 'tytul' ? 'Tytuł' : name,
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

const TRASY = [
  { path: 'dodatki/:dodatek/:ekran', component: EkranDodatkuStrona },
  { path: 'dodatki/:dodatek/:ekran/:id', component: EkranDodatkuStrona },
];

/** Nawigacja i ładowanie są asynchroniczne — czekamy, aż komponent wyśle żądanie. */
async function zadanie(http: HttpTestingController, url: string): Promise<TestRequest> {
  for (let i = 0; i < 50; i++) {
    const [pierwsze] = http.match(url);
    if (pierwsze) {
      return pierwsze;
    }
    await new Promise((r) => setTimeout(r, 0));
  }
  return http.expectOne(url);
}

describe('EkranDodatkuStrona (ogólna trasa ekranów dodatków)', () => {
  async function otworz(url: string, ekrany: EkranDodatku[] = [LISTA, FORMULARZ]) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter(TRASY)],
    });
    const http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    const nawigacja = harness.navigateByUrl(url);
    (await zadanie(http, '/api/v1/dodatki/ekrany')).flush(ekrany);
    await nawigacja;
    harness.detectChanges();
    return { http, harness, el: harness.routeNativeElement as HTMLElement };
  }

  async function ustabilizuj(harness: RouterTestingHarness) {
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  it('lista: tytuł z rejestru, dynamiczna lista z endpointów dodatku, przycisk Nowy i edytor układu', async () => {
    const { http, harness, el } = await otworz('/dodatki/mojekpir.notatki/lista');
    (await zadanie(http, LISTA.metadaneUrl)).flush({
      columns: [
        {
          name: 'tytul',
          label: 'Tytuł',
          type: 'text',
          order: 1,
          sortable: false,
          sortKey: null,
          format: null,
        },
      ],
      filters: [],
      sorts: [],
    });
    await ustabilizuj(harness);
    http
      .expectOne((r) => r.url === '/api/v1/notatki')
      .flush({ items: [{ id: 'n1', tytul: 'Zadzwonić' }], nextCursor: null });
    await ustabilizuj(harness);

    expect(el.querySelector('h1')?.textContent).toContain('Notatki');
    expect(el.textContent).toContain('Zadzwonić');
    expect(el.textContent).toContain('Dostosuj widok');
    const nowy = Array.from(el.querySelectorAll('a')).find((a) => a.textContent?.includes('Nowy'));
    expect(nowy?.getAttribute('href')).toBe('/dodatki/mojekpir.notatki/formularz');
    const wiersz = Array.from(el.querySelectorAll('a')).find((a) =>
      a.textContent?.includes('Zadzwonić'),
    );
    expect(wiersz?.getAttribute('href')).toBe('/dodatki/mojekpir.notatki/formularz/n1');
    http.verify();
  });

  it('formularz: nowy rekord wysyła POST na endpoint dodatku i przechodzi do jego adresu', async () => {
    const { http, harness, el } = await otworz('/dodatki/mojekpir.notatki/formularz');
    (await zadanie(http, FORMULARZ.metadaneUrl)).flush({
      ekran: FORMULARZ,
      pola: [pole('tytul', { required: true })],
      uklad: null,
    });
    await ustabilizuj(harness);

    const input = el.querySelector('input') as HTMLInputElement;
    input.value = 'Nowa notatka';
    input.dispatchEvent(new Event('input'));
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const post = http.expectOne({ method: 'POST', url: '/api/v1/notatki' });
    expect(post.request.body).toEqual({ tytul: 'Nowa notatka' });
    post.flush({ id: 'n9' });
    await ustabilizuj(harness);
    expect(TestBed.inject(Router).url).toBe('/dodatki/mojekpir.notatki/formularz/n9');
  });

  it('formularz: edycja odsyła wersję odczytaną z rekordu (współbieżność po stronie dodatku)', async () => {
    const { http, harness, el } = await otworz('/dodatki/mojekpir.notatki/formularz/n1');
    (await zadanie(http, FORMULARZ.metadaneUrl)).flush({
      ekran: FORMULARZ,
      pola: [pole('tytul')],
      uklad: null,
    });
    await ustabilizuj(harness);
    (await zadanie(http, '/api/v1/notatki/n1')).flush({ id: 'n1', wersja: 2, tytul: 'Stary' });
    await ustabilizuj(harness);

    expect(el.textContent).toContain('Usuń');
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const put = http.expectOne({ method: 'PUT', url: '/api/v1/notatki/n1' });
    expect(put.request.body).toEqual({ id: 'n1', wersja: 2, tytul: 'Stary' });
    put.flush({ id: 'n1', wersja: 3, tytul: 'Stary' });
    await ustabilizuj(harness);
    expect(el.textContent).toContain('Wróć do listy');
  });

  it('formularz tylko do odczytu nie pokazuje usuwania', async () => {
    const { http, harness, el } = await otworz('/dodatki/mojekpir.notatki/formularz/n1');
    (await zadanie(http, FORMULARZ.metadaneUrl)).flush({
      ekran: { ...FORMULARZ, mozeZapisywac: false },
      pola: [pole('tytul', { editable: false })],
      uklad: null,
    });
    await ustabilizuj(harness);
    (await zadanie(http, '/api/v1/notatki/n1')).flush({ id: 'n1', wersja: 1, tytul: 'A' });
    await ustabilizuj(harness);
    expect(el.textContent).not.toContain('Usuń');
  });

  it('nieznany ekran (dodatek niezainstalowany albo brak uprawnienia) pokazuje komunikat', async () => {
    const { el, http } = await otworz('/dodatki/obcy/lista', []);
    expect(el.textContent).toContain('Ten ekran dodatku jest niedostępny');
    http.verify();
  });
});
