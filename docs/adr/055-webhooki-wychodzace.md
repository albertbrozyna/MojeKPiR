# ADR-055: Webhooki wychodzące per tenant

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 22
- **Decydujący:** właściciel projektu

## Kontekst

PLAN etap 22: firma ma móc subskrybować zdarzenia integracyjne i dostawać je na własny adres HTTPS (integracje z ERP, CRM, automatyzacją). Mamy już bezpieczny transport (ADR-047: ochrona SSRF/DNS rebinding, allowlista hostów instancji, HMAC, sekret szyfrowany kopertowo) i outbox z retry/backoffem/dead-letterem (ADR-008). Nie wolno obejść izolacji tenantów, RLS, authz ani audytu, a sekrety nie mogą trafić do repo/logów.

## Decyzja

1. **Subskrypcja** (`SubskrypcjaWebhooka`, tabela `webhooki_subskrypcje`, RLS): nazwa, adres HTTPS, lista typów zdarzeń (`nazwa.vN`), flaga aktywności, sekret HMAC `whsec_…` zaszyfrowany kopertowo (cel `webhook-sekret`, re-szyfrowanie po rotacji DEK). Sekret jest jawny **tylko** w odpowiedzi tworzenia i rotacji (`Cache-Control: no-store`), nie ma go w odczytach, audycie ani logach. Adres przechodzi tę samą politykę co akcje własne (`WebhookUrlPolicy`: https, port 443, host publiczny + allowlista `Akcje:Webhook:DozwoloneHosty`, domyślnie pusta = wyłączone).
2. **Katalog zdarzeń** = kontrakty `[EventContract]` z `EventContractRegistry` (także z pluginów), które niosą `TenantId`, z wyłączeniem wewnętrznych prefiksów `identity.`, `webhooki.`, `akcje.` (dane tożsamości, ochrona przed pętlą). Typ spoza katalogu jest odrzucany przy zapisie. Koperta wysyłana odbiorcy: `{ id, type, tenantId, occurredAt, data }`, gdzie `id` = identyfikator dostawy (stały przy ponowieniach — klucz deduplikacji), a `data` to ładunek zdarzenia (typy proste, ADR-008). Kontrakt jest wersjonowany: zmiana niezgodna = nowa wersja (`.v2`), subskrypcje wskazują wersję jawnie.
3. **Dostarczanie przez outbox, dwa kroki.** (a) Fan-out: otwarty generyczny `WebhookFanOutHandler<TEvent> : IEventHandler<TEvent>` rejestrowany dla każdego kontraktu; dla zdarzenia ze zgodnym `TenantId` tworzy `DostawaWebhooka` (tabela `webhooki_dostawy`, RLS) dla każdej aktywnej, pasującej subskrypcji tenanta. Dostawa raisuje `webhooki.delivery-requested.v1` (kolejna wiadomość outboxa). (b) `DostawaWebhookaHandler` wykonuje jedną próbę przez `IWebhookSender`, który **reużywa** `IWebhookTransport`/`SafeWebhookTransport` i podpis z ADR-047 (bez drugiej implementacji SSRF/HMAC).
4. **Retry/backoff/dead-letter.** Błąd przejściowy (5xx, 408, 429, sieć, timeout) zapisuje próbę w niezależnej transakcji (żeby dziennik przetrwał wycofanie transakcji outboxa) i rzuca wyjątek — outbox ponawia z wykładniczym backoffem z jitterem (`Outbox:*`). Własny limit `Webhooki:MaksProb` (domyślnie 6, musi być ≤ `Outbox:MaxAttempts`=8) kończy się statusem `Martwa` (dead-letter widoczny w API tenanta, `…/dostawy?status=Martwa`) bez dead-lettera outboxa. Błąd trwały (pozostałe 4xx, 3xx, adres niepubliczny, subskrypcja wyłączona/usunięta) = `Niepowodzenie` bez ponowień. `POST …/dostawy/{id}/ponow` (tylko `Martwa`/`Niepowodzenie`, nie test) zeruje próby i planuje dostawę od nowa z tym samym `id`.
5. **Podpis i anty-replay.** Nagłówki: `X-MojeKpir-Delivery`, `X-MojeKpir-Event`, `X-MojeKpir-Timestamp` (sekundy Unix, ustawiane przy **każdej** próbie), `X-MojeKpir-Signature: v1=hex(HMAC-SHA256(sekret, "{timestamp}.{body}"))`. Odbiorca odrzuca znacznik starszy/nowszy niż okno (zalecane 300 s, `Webhooki:OknoPowtorzenSekundy`) i deduplikuje po `X-MojeKpir-Delivery`. Referencyjna weryfikacja: `WebhookSignature.Verify` (stały czas porównania).
6. **Dziennik dostaw:** status (`Oczekuje|Ponawianie|Dostarczona|Niepowodzenie|Martwa`), liczba prób, ostatni kod HTTP i **skrócona** odpowiedź (≤ 1000 znaków, bez nagłówków; przy błędzie sieci tylko kod/nazwa typu wyjątku). Ładunek nie jest zwracany w API (tylko w bazie, potrzebny do ponowienia).
7. **Test-ping:** `POST /api/v1/webhooki/{id}/ping` wysyła synchronicznie syntetyczne `webhooki.ping.v1` tą samą ścieżką (SSRF, podpis, polityka adresu) i zapisuje wpis `test` w dzienniku (bez outboxa i ponowień).
8. **Limity per tenant** (`Webhooki:*`): 20 subskrypcji, 1000 otwartych dostaw (po przekroczeniu nowe zdarzenia nie są planowane — ostrzeżenie w logu), 5 test-pingów/min, ≤ 50 typów zdarzeń i 64 KiB ładunku.
9. **Uprawnienia** (PERMISSIONS.md): `webhooki.odczyt` (jak inne `*.odczyt`) i `webhooki.zarzadzanie` (`[TylkoWlasciciel]` — zapis wysyła dane firmy poza system). Trasy: `/api/v1/webhooki` (zamiast `webhooki-wychodzace` z PLAN — krótsza, spójna z resztą API; odchylenie zaakceptować wraz z ADR).
10. **MCP:** operacje zwracające sekret (`POST /webhooki`, `POST /webhooki/{id}/rotacja-sekretu`) są wykluczone z MCP (sekrety nie przechodzą przez agenta); pozostałe są narzędziami, a `ping`/`ponow` wymagają `confirm` (skutek zewnętrzny).

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Osobny job odpytujący `webhooki_dostawy` | Duplikuje outbox (backoff, współbieżność `SKIP LOCKED`); trzeba by utrzymywać drugi mechanizm retry. |
| Wysyłka w transakcji outboxa zdarzenia domenowego | Jedna wolna subskrypcja blokowałaby inne handlery tego zdarzenia; brak niezależnego dead-lettera per subskrypcja. |
| Własna implementacja klienta HTTP/podpisu | Dwie ścieżki SSRF do utrzymania; ADR-047 wymaga jednej. |
| Rejestr zdarzeń publicznych przez atrybut na każdym zdarzeniu | Wymagałby edycji istniejących zdarzeń (OCP); wystarczy lista wyłączonych prefiksów + wymóg `TenantId`. |

## Konsekwencje

- **Pozytywne:** nowy moduł/plugin ze zdarzeniem `[EventContract]` z `TenantId` staje się subskrybowalny bez zmian w kodzie webhooków; ponowienia i dead-letter korzystają z jednego mechanizmu.
- **Negatywne / koszty:** (1) fan-out dopisuje jedną wiadomość outboxa na dostawę — przy dużej liczbie zdarzeń rośnie `outbox_messages` (job retencji, ADR-008); (2) `inbox_consumed.consumer` poszerzone do 600 znaków (nazwa zamkniętego typu generycznego); (3) dziennik dostaw rośnie bez retencji (BACKLOG O-22-1); (4) kolejność dostaw nie jest gwarantowana (ponowienia, `SKIP LOCKED`) — odbiorca używa `occurredAt`/`id`; (5) `occurredAt` w kopercie to czas fan-outu, nie czas zdarzenia domenowego (zdarzenia nie niosą czasu — ADR-008); (6) jeśli `Outbox:MaxAttempts` < `Webhooki:MaksProb`, dead-letter wykona outbox, a dostawa pozostanie `Ponawianie` — walidacja konfiguracji w BACKLOG O-22-2.
- **Egzekwowanie:** `WebhookiTests` (authz: brak tokena/zła rola/obcy tenant, walidacja, happy path, podpis i okno replay, backoff, dead-letter, ponowienie, ping, limity, izolacja), `WebhookiDomainTests`, `WebhookSignatureTests`, `PermissionCatalogTests`, `Mcp.Tests` (pokrycie i wykluczenia), testy architektury.

## Źródła i data weryfikacji

Wzorzec podpisu z znacznikiem czasu i deduplikacją po identyfikatorze dostawy — powszechna praktyka webhooków (m.in. Stripe, GitHub); zastosowano własny format zgodny z ADR-047. Stron dostawców nie weryfikowano w tej sesji (nie dotyczy przepisów podatkowych).
