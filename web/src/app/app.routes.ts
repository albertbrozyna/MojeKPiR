import { Routes } from '@angular/router';
import { goscGuard, zalogowanyGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  {
    path: 'logowanie',
    title: 'Logowanie',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/login/login').then((m) => m.Login),
  },
  {
    path: 'rejestracja',
    title: 'Rejestracja',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/auth/rejestracja').then((m) => m.Rejestracja),
  },
  {
    path: 'potwierdz-email',
    title: 'Potwierdzenie adresu e-mail',
    loadComponent: () => import('./features/auth/potwierdz-email').then((m) => m.PotwierdzEmail),
  },
  {
    path: 'nie-pamietam-hasla',
    title: 'Odzyskiwanie hasła',
    canActivate: [goscGuard],
    loadComponent: () =>
      import('./features/auth/zapomnialem-hasla').then((m) => m.ZapomnialemHasla),
  },
  {
    path: 'reset-hasla',
    title: 'Nowe hasło',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/auth/reset-hasla').then((m) => m.ResetHasla),
  },
  {
    path: 'konto',
    title: 'Konto',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/konto/konto').then((m) => m.Konto),
  },
  {
    path: 'konto/potwierdz-email',
    title: 'Potwierdzenie zmiany e-mail',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/konto/potwierdz-zmiane-email').then((m) => m.PotwierdzZmianeEmail),
  },
  {
    path: 'konto/mfa',
    title: 'Uwierzytelnianie dwuskładnikowe',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/konto/mfa').then((m) => m.Mfa),
  },
  {
    path: 'firma/nowa',
    title: 'Nowa firma',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/firma/nowa-firma').then((m) => m.NowaFirma),
  },
  {
    path: 'ustawienia/czlonkowie',
    title: 'Członkowie firmy',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/czlonkowie').then((m) => m.Czlonkowie),
  },
  {
    path: 'ustawienia/role',
    title: 'Role i uprawnienia',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/role').then((m) => m.RoleStrona),
  },
  {
    path: 'ustawienia/klucze-api',
    title: 'Klucze API',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/klucze-api').then((m) => m.KluczeApi),
  },
  {
    path: 'ustawienia/audyt',
    title: 'Dziennik audytu',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/audyt').then((m) => m.Audyt),
  },
  {
    path: 'ustawienia/akcje',
    title: 'Przyciski i akcje',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/akcje-strona').then((m) => m.AkcjeStrona),
  },
  {
    path: 'wymiana',
    title: 'Wymiana danych',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/wymiana/wymiana').then((m) => m.Wymiana),
  },
  {
    path: 'wyciagi',
    title: 'Wyciągi bankowe',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/wyciagi/wyciagi').then((m) => m.Wyciagi),
  },
  {
    path: 'wyciagi/parowanie',
    title: 'Dopasowanie przelewów',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/wyciagi/parowanie').then((m) => m.Parowanie),
  },
  {
    path: 'wyciagi/parowanie/ustawienia',
    title: 'Ustawienia dopasowania',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/wyciagi/parowanie-ustawienia').then((m) => m.ParowanieUstawienia),
  },
  {
    path: 'wyciagi/transakcje/:id',
    title: 'Przelew z wyciągu',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/wyciagi/transakcja').then((m) => m.TransakcjaEkran),
  },
  {
    path: 'ustawienia/webhooki',
    title: 'Webhooki',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/webhooki/webhooki').then((m) => m.Webhooki),
  },
  {
    path: 'ustawienia/pola-wlasne',
    title: 'Pola własne',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ustawienia/pola-wlasne/pola-wlasne').then((m) => m.PolaWlasne),
  },
  {
    path: 'ustawienia/slowniki',
    title: 'Słowniki',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ustawienia/slowniki/slowniki-lista').then((m) => m.SlownikiLista),
  },
  {
    path: 'ustawienia/slowniki/:kod',
    title: 'Słownik',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ustawienia/slowniki/slownik-formularz').then((m) => m.SlownikFormularz),
  },
  {
    path: 'ustawienia/dodatki',
    title: 'Dodatki',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/dodatki').then((m) => m.Dodatki),
  },
  {
    // Ekrany dodatków z metadanych (ADR-069) — jedna ogólna trasa, bez przebudowy SPA dla nowego dodatku.
    path: 'dodatki/:dodatek/:ekran',
    title: 'Dodatek',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/dodatki/ekran-dodatku').then((m) => m.EkranDodatkuStrona),
  },
  {
    path: 'dodatki/:dodatek/:ekran/:id',
    title: 'Dodatek',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/dodatki/ekran-dodatku').then((m) => m.EkranDodatkuStrona),
  },
  {
    path: 'zaproszenie',
    title: 'Zaproszenie',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/zaproszenie').then((m) => m.Zaproszenie),
  },
  {
    path: 'kontrahenci',
    title: 'Kontrahenci',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kontrahenci/kontrahenci-lista').then((m) => m.KontrahenciLista),
  },
  {
    path: 'kontrahenci/nowy',
    title: 'Nowy kontrahent',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kontrahenci/kontrahent-formularz').then((m) => m.KontrahentFormularz),
  },
  {
    path: 'kontrahenci/:id',
    title: 'Kontrahent',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kontrahenci/kontrahent-formularz').then((m) => m.KontrahentFormularz),
  },
  {
    path: 'kpir',
    title: 'Księga KPiR',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-ksiega').then((m) => m.KpirKsiega),
  },
  {
    path: 'kpir/zapis/nowy',
    title: 'Nowy zapis księgi',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-zapis').then((m) => m.KpirZapis),
  },
  {
    path: 'kpir/zapis/:id',
    title: 'Zapis księgi',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-zapis').then((m) => m.KpirZapis),
  },
  {
    path: 'kpir/bufor',
    title: 'Bufor księgi',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-bufor').then((m) => m.KpirBufor),
  },
  {
    path: 'kpir/okresy',
    title: 'Okresy księgi',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-okresy').then((m) => m.KpirOkresy),
  },
  {
    path: 'kpir/autoksiegowanie',
    title: 'Auto-księgowanie',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kpir/kpir-autoksiegowanie').then((m) => m.KpirAutoksiegowanie),
  },
  {
    path: 'kpir/podsumowanie/:okres',
    title: 'Podsumowanie miesiąca księgi',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kpir/kpir-podsumowanie').then((m) => m.KpirPodsumowanie),
  },
  {
    path: 'kpir/spisy',
    title: 'Spisy z natury',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-spisy').then((m) => m.KpirSpisy),
  },
  {
    path: 'kpir/spisy/nowy',
    title: 'Nowy spis z natury',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-spis').then((m) => m.KpirSpis),
  },
  {
    path: 'kpir/spisy/:id',
    title: 'Spis z natury',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-spis').then((m) => m.KpirSpis),
  },
  {
    path: 'srodki-trwale',
    title: 'Środki trwałe',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/srodki-trwale/srodki-trwale').then((m) => m.SrodkiTrwale),
  },
  {
    path: 'srodki-trwale/plan',
    title: 'Plan amortyzacji',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/srodki-trwale/plan-amortyzacji').then((m) => m.PlanAmortyzacji),
  },
  {
    path: 'srodki-trwale/jpk',
    title: 'JPK_ST',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/srodki-trwale/srodki-trwale-jpk').then((m) => m.SrodkiTrwaleJpk),
  },
  {
    path: 'srodki-trwale/nowy',
    title: 'Przyjęcie środka trwałego',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/srodki-trwale/srodek-trwaly').then((m) => m.SrodekTrwalyKarta),
  },
  {
    path: 'srodki-trwale/:id',
    title: 'Karta środka trwałego',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/srodki-trwale/srodek-trwaly').then((m) => m.SrodekTrwalyKarta),
  },
  {
    path: 'ksef',
    title: 'KSeF',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/ksef').then((m) => m.Ksef),
  },
  {
    path: 'ksef/wysylki/:id',
    title: 'Wysyłka do KSeF',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/wysylka-ksef').then((m) => m.WysylkaKsefKarta),
  },
  {
    path: 'ksef/offline',
    title: 'Faktury offline',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/faktury-offline').then((m) => m.FakturyOffline),
  },
  {
    path: 'ksef/offline/:id',
    title: 'Faktura offline',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ksef/faktura-offline').then((m) => m.FakturaOfflineKarta),
  },
  {
    path: 'ksef/zakupy',
    title: 'Zakupy z KSeF',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/zakupy-ksef').then((m) => m.ZakupyKsef),
  },
  {
    path: 'ksef/zakupy/:id',
    title: 'Faktura zakupu z KSeF',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/zakup-ksef').then((m) => m.ZakupKsefKarta),
  },
  {
    path: 'ksef/uzgodnienie',
    title: 'Uzgodnienie z KSeF',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/uzgodnienie-ksef').then((m) => m.UzgodnienieZKsef),
  },
  {
    path: 'ksef/uzgodnienie/miesiac/:miesiac',
    title: 'Uzgodnienie z KSeF',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/uzgodnienie-ksef').then((m) => m.UzgodnienieZKsef),
  },
  {
    path: 'ksef/uzgodnienie/:id',
    title: 'Różnica z KSeF',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ksef/roznica-ksef').then((m) => m.RoznicaKsefKarta),
  },
  {
    path: 'pojazdy',
    title: 'Pojazdy',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pojazdy/pojazdy').then((m) => m.Pojazdy),
  },
  {
    path: 'pojazdy/nowy',
    title: 'Nowy pojazd',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pojazdy/pojazd').then((m) => m.Pojazd),
  },
  {
    path: 'pojazdy/:id',
    title: 'Pojazd',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pojazdy/pojazd').then((m) => m.Pojazd),
  },
  {
    path: 'kpir/ewidencje',
    title: 'Ewidencje sprzedaży',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-ewidencje').then((m) => m.KpirEwidencje),
  },
  {
    path: 'kpir/ewidencje/nowa',
    title: 'Nowa ewidencja sprzedaży',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-ewidencja').then((m) => m.KpirEwidencja),
  },
  {
    path: 'kpir/ewidencje/:id',
    title: 'Ewidencja sprzedaży',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-ewidencja').then((m) => m.KpirEwidencja),
  },
  {
    path: 'kpir/faktury-kasowe',
    title: 'Faktury kasowe',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kpir/kpir-faktury-kasowe').then((m) => m.KpirFakturyKasowe),
  },
  {
    path: 'kpir/faktury-kasowe/nowa',
    title: 'Nowa faktura kasowa',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kpir/kpir-faktura-kasowa').then((m) => m.KpirFakturaKasowa),
  },
  {
    path: 'kpir/faktury-kasowe/z-rozrachunkow',
    title: 'Faktury kasowe z rozrachunków',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kpir/kpir-faktury-kasowe-z-rozrachunkow').then(
        (m) => m.KpirFakturyKasoweZRozrachunkow,
      ),
  },
  {
    path: 'kpir/faktury-kasowe/:id',
    title: 'Faktura kasowa',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kpir/kpir-faktura-kasowa').then((m) => m.KpirFakturaKasowa),
  },
  {
    path: 'kpir/rok',
    title: 'Dochód roczny i zamknięcie roku',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-rok').then((m) => m.KpirRok),
  },
  {
    path: 'kpir/jpk',
    title: 'JPK_PKPIR',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-jpk').then((m) => m.KpirJpk),
  },
  {
    path: 'kpir/jpk/:id',
    title: 'Plik JPK',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kpir/kpir-jpk-plik').then((m) => m.KpirJpkPlik),
  },
  {
    path: 'faktury',
    title: 'Faktury sprzedaży',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/faktury/faktury-lista').then((m) => m.FakturyLista),
  },
  {
    path: 'faktury/nowa',
    title: 'Nowa faktura',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/faktury/faktura').then((m) => m.FakturaEkran),
  },
  {
    path: 'faktury/:id',
    title: 'Faktura',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/faktury/faktura').then((m) => m.FakturaEkran),
  },
  {
    path: 'zakupy',
    title: 'Dokumenty zakupu',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zakupy/zakupy-lista').then((m) => m.ZakupyLista),
  },
  {
    path: 'zakupy/nowy',
    title: 'Nowy dokument zakupu',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zakupy/zakup').then((m) => m.ZakupEkran),
  },
  {
    path: 'zakupy/:id',
    title: 'Dokument zakupu',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zakupy/zakup').then((m) => m.ZakupEkran),
  },
  {
    path: 'faktury-cykliczne',
    title: 'Faktury cykliczne',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/cykliczne/harmonogramy-lista').then((m) => m.HarmonogramyLista),
  },
  {
    path: 'faktury-cykliczne/nowy',
    title: 'Nowa faktura cykliczna',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/cykliczne/harmonogram-formularz').then((m) => m.HarmonogramFormularz),
  },
  {
    path: 'faktury-cykliczne/:id/edycja',
    title: 'Zmiana faktury cyklicznej',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/cykliczne/harmonogram-formularz').then((m) => m.HarmonogramFormularz),
  },
  {
    path: 'faktury-cykliczne/:id',
    title: 'Faktura cykliczna',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/cykliczne/harmonogram').then((m) => m.HarmonogramEkran),
  },
  {
    path: 'zalaczniki',
    title: 'Załączniki',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/zalaczniki/zalaczniki-lista').then((m) => m.ZalacznikiLista),
  },
  {
    path: 'zalaczniki/po-retencji',
    title: 'Załączniki po upływie retencji',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/zalaczniki/zalaczniki-po-retencji').then((m) => m.ZalacznikiPoRetencji),
  },
  {
    path: 'zalaczniki/:id',
    title: 'Załącznik',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/zalaczniki/zalacznik-karta').then((m) => m.ZalacznikKarta),
  },
  {
    path: 'raport-zgodnosci',
    title: 'Raport zgodności',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/raport-zgodnosci/raport-zgodnosci').then((m) => m.RaportZgodnosciEkran),
  },
  {
    path: 'zdrowie-ksiegi',
    title: 'Zdrowie księgi',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/zdrowie-ksiegi/zdrowie-ksiegi').then((m) => m.ZdrowieKsiegiEkran),
  },
  {
    path: 'przelewy',
    title: 'Przelewy',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/przelewy/paczki-lista').then((m) => m.PaczkiLista),
  },
  {
    path: 'przelewy/ustawienia',
    title: 'Ustawienia przelewów',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/przelewy/przelewy-ustawienia').then((m) => m.PrzelewyUstawienia),
  },
  {
    path: 'przelewy/nowa',
    title: 'Nowa paczka przelewów',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/przelewy/paczka-formularz').then((m) => m.PaczkaFormularz),
  },
  {
    path: 'przelewy/:id/edycja',
    title: 'Zmiana paczki przelewów',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/przelewy/paczka-formularz').then((m) => m.PaczkaFormularz),
  },
  {
    path: 'przelewy/:id',
    title: 'Paczka przelewów',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/przelewy/paczka').then((m) => m.PaczkaEkran),
  },
  {
    path: 'rozrachunki',
    title: 'Rozrachunki',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/rozrachunki/rozrachunki-lista').then((m) => m.RozrachunkiLista),
  },
  {
    path: 'rozrachunki/nowy',
    title: 'Nowy rozrachunek',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/rozrachunki/rozrachunek-nowy').then((m) => m.RozrachunekNowy),
  },
  {
    path: 'rozrachunki/:id',
    title: 'Rozrachunek',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/rozrachunki/rozrachunek').then((m) => m.RozrachunekEkran),
  },
  {
    path: 'roznice-kursowe',
    title: 'Różnice kursowe',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/rozrachunki/roznice-kursowe').then((m) => m.RozniceKursowe),
  },
  {
    path: 'windykacja',
    title: 'Noty i wezwania',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/rozrachunki/pisma-lista').then((m) => m.PismaLista),
  },
  {
    path: 'windykacja/nowe',
    title: 'Nowe pismo',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/rozrachunki/pismo-nowe').then((m) => m.PismoNowe),
  },
  {
    path: 'windykacja/:id',
    title: 'Nota lub wezwanie',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/rozrachunki/pismo').then((m) => m.PismoEkran),
  },
  {
    path: 'platnosci',
    title: 'Płatności',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/rozrachunki/platnosci-lista').then((m) => m.PlatnosciLista),
  },
  {
    path: 'platnosci/nowa',
    title: 'Nowa płatność',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/rozrachunki/platnosc').then((m) => m.PlatnoscEkran),
  },
  {
    path: 'platnosci/:id',
    title: 'Płatność',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/rozrachunki/platnosc').then((m) => m.PlatnoscEkran),
  },
  {
    path: 'kategorie-kosztow',
    title: 'Kategorie kosztów',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/zakupy/kategorie-kosztow').then((m) => m.KategorieKosztow),
  },
  {
    path: 'vat/ewidencja',
    title: 'Ewidencja VAT',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-ewidencja').then((m) => m.VatEwidencja),
  },
  {
    path: 'vat/ewidencja/:id',
    title: 'Zapis VAT',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-zapis').then((m) => m.VatZapis),
  },
  {
    path: 'vat/oznaczenia',
    title: 'Oznacz wiele zapisów',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-oznaczenia').then((m) => m.VatOznaczenia),
  },
  {
    path: 'vat/rozliczenia',
    title: 'Rozliczenia VAT',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-rozliczenia').then((m) => m.VatRozliczenia),
  },
  {
    path: 'vat/wplaty',
    title: 'Wpłaty VAT',
    pathMatch: 'full',
    data: { modul: 'vat', rodzaj: 'wplaty' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-rejestr').then((m) => m.PitRejestr),
  },
  {
    path: 'vat/wplaty/:id',
    title: 'Wpłata VAT',
    data: { modul: 'vat', rodzaj: 'wplaty' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-rejestr').then((m) => m.PitRejestr),
  },
  {
    path: 'vat/jpk',
    title: 'JPK_V7',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-jpk').then((m) => m.VatJpk),
  },
  {
    path: 'vat/ue',
    title: 'Informacje VAT-UE',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-ue').then((m) => m.VatUe),
  },
  {
    path: 'vat/ue/:miesiac',
    title: 'Informacja VAT-UE',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/vat/vat-ue-informacja').then((m) => m.VatUeInformacja),
  },
  {
    path: 'vat/rozliczenia/:okres',
    title: 'Rozliczenie VAT',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/vat/vat-rozliczenie').then((m) => m.VatRozliczenieEkran),
  },
  {
    path: 'zus/skladki',
    title: 'Składki ZUS',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zus/zus-skladki').then((m) => m.ZusSkladki),
  },
  {
    path: 'zus/skladki/:miesiac',
    title: 'Składki ZUS miesiąca',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zus/zus-miesiac').then((m) => m.ZusMiesiac),
  },
  {
    path: 'zus/platnosci',
    title: 'Wpłaty do ZUS',
    pathMatch: 'full',
    data: { rodzaj: 'platnosci' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zus/zus-rejestr').then((m) => m.ZusRejestr),
  },
  {
    path: 'zus/platnosci/:id',
    title: 'Wpłata do ZUS',
    data: { rodzaj: 'platnosci' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zus/zus-rejestr').then((m) => m.ZusRejestr),
  },
  {
    path: 'zus/ustawienia',
    title: 'Ustawienia ZUS',
    pathMatch: 'full',
    data: { rodzaj: 'ustawienia' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zus/zus-rejestr').then((m) => m.ZusRejestr),
  },
  {
    path: 'zus/ustawienia/:id',
    title: 'Ustawienie ZUS',
    data: { rodzaj: 'ustawienia' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/zus/zus-rejestr').then((m) => m.ZusRejestr),
  },
  {
    path: 'ewidencja-przychodow',
    title: 'Ewidencja przychodów',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ryczalt/ewidencja').then((m) => m.EwidencjaPrzychodow),
  },
  {
    path: 'ewidencja-przychodow/nowy',
    title: 'Nowy zapis ewidencji',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ryczalt/wpis-ewidencji').then((m) => m.WpisEwidencjiStrona),
  },
  {
    path: 'ewidencja-przychodow/miesiace',
    title: 'Miesiące ewidencji przychodów',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ryczalt/miesiace-ewidencji').then((m) => m.MiesiaceEwidencji),
  },
  {
    path: 'ewidencja-przychodow/jpk',
    title: 'JPK_EWP',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ryczalt/ryczalt-jpk').then((m) => m.RyczaltJpk),
  },
  {
    path: 'ewidencja-przychodow/:id',
    title: 'Zapis ewidencji',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ryczalt/wpis-ewidencji').then((m) => m.WpisEwidencjiStrona),
  },
  {
    path: 'ryczalt',
    title: 'Ryczałt od przychodów',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ryczalt/ryczalt-okresy').then((m) => m.RyczaltOkresy),
  },
  {
    path: 'ryczalt/:okres',
    title: 'Ryczałt za okres',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ryczalt/ryczalt-okres').then((m) => m.RyczaltOkresStrona),
  },
  {
    path: 'pit/zaliczki',
    title: 'Zaliczki PIT',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-zaliczki').then((m) => m.PitZaliczki),
  },
  {
    path: 'pit/zaliczki/:okres',
    title: 'Zaliczka PIT',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-zaliczka').then((m) => m.PitZaliczka),
  },
  {
    path: 'pit/symulator',
    title: 'Symulator form opodatkowania',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-symulator').then((m) => m.PitSymulator),
  },
  {
    path: 'symulacje/zakup',
    title: 'Symulator zakupu',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/symulacje/symulator-zakupu').then((m) => m.SymulatorZakupu),
  },
  {
    path: 'pit/odliczenia',
    title: 'Odliczenia i straty PIT',
    pathMatch: 'full',
    data: { rodzaj: 'odliczenia' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-rejestr').then((m) => m.PitRejestr),
  },
  {
    path: 'pit/odliczenia/:id',
    title: 'Odliczenie PIT',
    data: { rodzaj: 'odliczenia' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-rejestr').then((m) => m.PitRejestr),
  },
  {
    path: 'pit/wplaty',
    title: 'Wpłaty PIT',
    pathMatch: 'full',
    data: { rodzaj: 'wplaty' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-rejestr').then((m) => m.PitRejestr),
  },
  {
    path: 'pit/wplaty/:id',
    title: 'Wpłata PIT',
    data: { rodzaj: 'wplaty' },
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/pit/pit-rejestr').then((m) => m.PitRejestr),
  },
  {
    path: 'katalog',
    title: 'Katalog towarów i usług',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/katalog/katalog-lista').then((m) => m.KatalogLista),
  },
  {
    path: 'katalog/nowy',
    title: 'Nowa pozycja katalogu',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/katalog/katalog-formularz').then((m) => m.KatalogFormularz),
  },
  {
    path: 'katalog/:id',
    title: 'Pozycja katalogu',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/katalog/katalog-formularz').then((m) => m.KatalogFormularz),
  },
  {
    path: 'firma/wydruki',
    title: 'Wydruki i e-mail',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/firma/wydruki').then((m) => m.Wydruki),
  },
  {
    path: 'firma',
    title: 'Firma',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/firma/firma-strona').then((m) => m.FirmaStrona),
  },
  {
    path: 'raporty',
    title: 'Raporty',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/raporty/raporty').then((m) => m.Raporty),
  },
  {
    path: 'raporty/nowy',
    title: 'Nowy raport',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/raporty/edytor-raportu').then((m) => m.EdytorRaportu),
  },
  {
    path: 'raporty/:id/edycja',
    title: 'Edycja raportu',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/raporty/edytor-raportu').then((m) => m.EdytorRaportu),
  },
  {
    path: 'agent',
    title: 'Agent AI',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/agent/agent').then((m) => m.AgentStrona),
  },
  {
    path: 'kalendarz',
    title: 'Kalendarz',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kalendarz/kalendarz').then((m) => m.Kalendarz),
  },
  {
    path: 'kalendarz/terminy',
    title: 'Terminy własne',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kalendarz/terminy-wlasne').then((m) => m.TerminyWlasne),
  },
  {
    path: 'powiadomienia',
    title: 'Powiadomienia',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/powiadomienia/powiadomienia').then((m) => m.PowiadomieniaStrona),
  },
  {
    path: 'powiadomienia/preferencje',
    title: 'Preferencje powiadomień',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/powiadomienia/preferencje').then((m) => m.PreferencjePowiadomienStrona),
  },
  {
    path: 'ustawienia/numeracja',
    title: 'Numeracja dokumentów',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/numeracja').then((m) => m.Numeracja),
  },
  {
    path: 'biuro',
    title: 'Biuro rachunkowe',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-start').then((m) => m.BiuroStart),
  },
  {
    path: 'biuro/accept-invitation',
    title: 'Zaproszenie do biura',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/biuro/biuro-zaproszenie').then((m) => m.BiuroZaproszenie),
  },
  {
    path: 'biuro/:id',
    title: 'Klienci biura',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-klienci').then((m) => m.BiuroKlienci),
  },
  {
    path: 'biuro/:id/zespol',
    title: 'Zespół biura',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-zespol').then((m) => m.BiuroZespol),
  },
  {
    path: 'biuro/:id/powiazania',
    title: 'Powiązania z klientami',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-powiazania').then((m) => m.BiuroPowiazania),
  },
  {
    path: 'ustawienia/dostep-biura',
    title: 'Dostęp biura rachunkowego',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/dostep-biura').then((m) => m.DostepBiura),
  },
  {
    path: '',
    title: 'Start',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/start/start').then((m) => m.Start),
  },
  { path: '**', redirectTo: '' },
];
