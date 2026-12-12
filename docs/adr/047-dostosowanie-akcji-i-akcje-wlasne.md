# ADR-047: Dostosowanie akcji (przycisków) i akcje własne (webhook)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 28c
- **Decydujący:** właściciel projektu

## Kontekst

CLAUDE.md („Akcje i przyciski”) wymaga, aby akcje (przyciski, menu, akcje masowe, skróty) pochodziły z rejestru i były konfigurowalne: widoczność wg uprawnień/stanu, kolejność, etykiety, grupy, ukrywanie oraz własne akcje definiowane konfiguracją lub w pluginach (np. wywołanie webhooka). Istniał `IActionCatalog` + `IActionProvider<T>` (ADR-044): serwer zwraca `_actions` z `Enabled`/`DisabledReason`, a SPA tylko renderuje.

## Decyzja

### 1. Potok akcji (kolejność jest częścią kontraktu)

`IActionCatalog.ForAsync(zasób, kontekst)`:

1. definicje z `IActionProvider<T>` (wbudowane) oraz z `IActionDefinitionSource` (np. akcje własne firmy),
2. **filtr uprawnień i stanu** (jak dotąd: brak uprawnienia → `Enabled=false` + powód; blokada stanu ma pierwszeństwo),
3. **dostosowania** (`IActionCustomizer`) — dostają wynik kroku 2.

Dostosowanie zmienia wyłącznie prezentację: ukrycie, `Label`, `Order`, `Group`, `Icon`, `Confirm`, `Shortcut`, `Style`. **Nie ustawia ani nie zmienia `Enabled`, `Method`, `Href`**, więc nie może nadać uprawnień; endpoint docelowy i tak egzekwuje authz po stronie serwera. Test: Viewer widzi zmienioną etykietę akcji „edytuj”, ale akcja nadal jest wyłączona („Brak uprawnienia.”), a wywołanie endpointu zwraca 403. Synchroniczne `For` pozostaje bez dostosowań (zgodność wsteczna).

`ResourceAction` dostał opcjonalne pola prezentacyjne (`order`, `group`, `icon`, `confirm`, `shortcut`, `style`); dodanie pól jest zgodne wstecz (kontrakt UI, ADR-044).

### 2. Katalog znanych akcji

Typ zasobu opisuje klasa `IActionResourceDescriptor` (kod stabilny, typ CLR zasobu w `_actions`, wyznaczenie identyfikatora, lista wbudowanych akcji z domyślną etykietą i wymaganym uprawnieniem). Nowy zasób lub plugin = nowa klasa (OCP). `GET /api/v1/akcje/katalog[?typZasobu=]` zwraca wszystkie znane akcje (wbudowane + własne firmy). Zasób bez deskryptora działa jak dotąd, ale nie jest dostosowywalny (dostosowanie wymaga akcji z katalogu — walidacja).

### 3. Dostosowania jako dane

Tabela `akcje_dostosowania` (tenant, `RLS`, `FORCE`): klucz `(tenant, [użytkownik], typ zasobu, kod akcji)` — unikalny osobno dla firmy (`uzytkownik_id IS NULL`) i dla użytkownika. Pola: `ukryta`, `etykieta`, `kolejnosc`, `grupa`, `ikona`, `potwierdzenie`, `skrot`, `styl` (null = domyślnie). Zasady:

- **Zakres:** `firma` (uprawnienie `akcje.dostosowanie`, tylko właściciel) lub `ja` (uprawnienie `akcje.preferencje`, widoczne tylko dla użytkownika; cudze osobiste dostosowania = 404).
- **Pierwszeństwo:** wiersz użytkownika zastępuje w całości wiersz firmy dla tej samej akcji.
- **Kolejność:** klucz = `Order` albo `indeks × 10`; sortowanie stabilne.
- **Walidacja (domena):** etykieta ≤ 80, grupa ≤ 64, potwierdzenie ≤ 300 znaków, ikona `[a-z0-9_]{1,48}`, skrót `[Ctrl+][Alt+][Shift+]` + jeden znak A–Z/0–9, styl z listy zamkniętej (`default/primary/secondary/success/warning/danger`) — wartości nie trafiają do SPA jako dowolne klasy/HTML; limit 500 dostosowań na zakres.
- Uprawnienia: `akcje.odczyt` (katalog i lista), `akcje.preferencje`, `akcje.dostosowanie` (tylko właściciel), `akcje.uruchamianie`.
- Endpointy: `GET /akcje/katalog`, `GET|POST /akcje/dostosowania`, `PUT|DELETE /akcje/dostosowania/{id}`. Zmiany są audytowane (`IAuditSubject`).

### 4. Akcje własne (webhook)

Agregat `AkcjaWlasna` (tabela `akcje_wlasne`, RLS): kod `wlasna.*`, typ zasobu, etykieta, **typ handlera** (rejestr `ICustomActionHandler`), konfiguracja (JSON), `Wlaczona`, sekret podpisu zaszyfrowany `IFieldEncryptor` (ADR-018; AAD: tenant + cel + id; `IReencryptable` po rotacji DEK; `[Wrazliwe]` — maskowany w audycie i logach). Akcje własne trafiają do `_actions` zasobu przez `IActionDefinitionSource` z uprawnieniem `akcje.uruchamianie` (ten sam filtr co wbudowane) i można je dostosowywać jak wbudowane.

Uruchomienie: `POST /akcje/wlasne/{id}/uruchom?zasobId=` → agregat zgłasza `AkcjaWlasnaUruchomiona` → **outbox** (ADR-008) → `AkcjaWlasnaUruchomionaHandler` przełącza kontekst na tenanta zdarzenia (RLS), odszyfrowuje sekret, woła handler typu i zapisuje wynik w **audycie** (`akcje.wlasna_wykonana`, sukces/porażka z kodem; samo zlecenie audytuje potok komend). Błąd przejściowy (sieć, 5xx, 408, 429, timeout) = wyjątek → backoff i dead-letter outboxa; błąd trwały (4xx, adres niedozwolony po zmianie konfiguracji, brak sekretu) = wpis porażki bez ponowień. Sekret jest zwracany **jednorazowo** (tworzenie, `POST …/rotacja-sekretu`); odczyt zwraca tylko `maSekret`.

**Typ `webhook`** (Infrastructure):

- tylko `https`, port 443, bez danych logowania i fragmentu, host = publiczna nazwa DNS (bez literałów IP, `localhost`, `*.local/.internal/.lan`, nazw jednoczłonowych);
- **allowlista hostów instancji** `Akcje:Webhook:DozwoloneHosty` (dokładny host, `*.domena` lub `*`): **domyślnie pusta = webhooki wyłączone** (deny by default); sprawdzana przy zapisie i ponownie przy wykonaniu;
- **ochrona SSRF / DNS rebinding:** `SafeWebhookTransport` rozwiązuje nazwę raz w `ConnectCallback`, wymaga, by **wszystkie** zwrócone adresy były publiczne (blokada: loopback, prywatne, link-local w tym metadane chmury, CGNAT, multicast, zarezerwowane, ULA, 6to4/NAT64/Teredo z osadzonym IPv4, IPv4-mapped) i łączy się z konkretnym zwalidowanym IP (brak drugiego rozwiązania); `UseProxy=false`, `AllowAutoRedirect=false` (3xx = błąd trwały), timeout (domyślnie 10 s, konfigurowalny 1–60), brak dekompresji, limit bufora odpowiedzi;
- **podpis:** nagłówki `X-MojeKpir-Delivery` (id wywołania), `X-MojeKpir-Timestamp` (Unix, s) i `X-MojeKpir-Signature: v1=<hex HMAC-SHA256(sekret, "{timestamp}.{body}")>`; odbiorca powinien odrzucać zbyt stare znaczniki czasu; treść: id wywołania, tenant, kod akcji, typ i id zasobu, użytkownik, czas (bez danych zasobu).

**Rozszerzalność:** nowy typ akcji = nowa klasa `ICustomActionHandler` (kod typu, walidacja konfiguracji, `ExecuteAsync`, `UsesSecret`) zarejestrowana w DI przez skanowanie assembly modułu/pluginu — bez edycji istniejących plików. Handler plugina dziedziczy wszystkie gwarancje potoku (RLS, audyt, outbox, szyfrowanie sekretu); transportu HTTP plugin nie dostaje „za darmo” — powinien użyć `IWebhookTransport`, żeby objąć go ochroną SSRF.

### 5. Frontend

`mkp-action-bar` honoruje `label/order(group)/icon/confirm/shortcut/style`: kolejność z tablicy, grupa = menu w miejscu pierwszej akcji, `confirm` = dialog z tekstem serwera, skrót po `KeyboardEvent.code` (ignorowany w polach edycji i dla akcji wyłączonych), styl → klasa tylko z białej listy, ikona tylko `[a-z0-9_]`. Edytor dostosowań: `/ustawienia/akcje` (pozycja menu z uprawnieniem `akcje.odczyt`). Ikony wymagają fontu ikon (nie jest jeszcze dołączony — BACKLOG).

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| Dostosowania w SPA (localStorage) | brak backendu | brak per-tenant, brak audytu, nie działa między urządzeniami, nie da się egzekwować | wymaganie: dane per tenant, serwerowo |
| Dostosowania przed filtrem uprawnień | prostsze | ryzyko nadania uprawnień przez konfigurację | bezpieczeństwo |
| Dowolny URL webhooka bez allowlisty instancji | wygoda | SSRF z rąk administratora firmy (właściciel tenantu ≠ operator instancji) | deny by default |
| Wywołanie webhooka synchronicznie w żądaniu | prostota | blokuje wątek, brak ponowień i audytu wyniku | outbox istnieje (ADR-008) |

## Konsekwencje

- **Pozytywne:** pełna konfiguracja przycisków bez kodu; akcje własne pod tymi samymi gwarancjami co reszta (tenant, RLS, audyt, szyfrowanie); nowe typy akcji jako nowe pliki.
- **Negatywne / koszty:** dodatkowy odczyt dostosowań przy każdej odpowiedzi z `_actions` (jedno zapytanie po indeksie; cache — BACKLOG O-28c-3); webhooki wymagają świadomej konfiguracji allowlisty przez operatora; tylko zasób „kontrahent” ma deskryptor (kolejne zasoby dodają swoje).
- **Egzekwowanie:** testy jednostkowe (polityka URL, klasyfikacja IP, potok akcji, domena), integracyjne API (authz, walidacja, happy path, brak nadawania uprawnień, podpis HMAC, audyt, brak wycieku sekretu do logów), scenariusze izolacji tenantów, testy architektury (`RequiresPermission`, snapshot `PERMISSIONS.md`, RLS dla tabel z `tenant_id`).

## Źródła i data weryfikacji

Brak źródeł zewnętrznych — decyzja projektowa. Wzorce: podpis webhooków HMAC z znacznikiem czasu (praktyka branżowa), zalecenia OWASP dla SSRF (nie weryfikowano stron w tej sesji; BACKLOG V-28c-1).
