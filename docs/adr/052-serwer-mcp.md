# ADR-052: Serwer MCP (agent AI obsługuje aplikację przez narzędzia)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 17c
- **Decydujący:** właściciel projektu

## Kontekst

Właściciel chce, aby agent AI mógł „klikać po aplikacji”, czyli wykonywać każdą funkcjonalność przez narzędzia MCP (Model Context Protocol), oraz aby jeden obszerny przewodnik pozwalał pracować bez serii zapytań rozpoznawczych. Pierwotny zakres PLAN 17c był tylko do odczytu; wymaganie rozszerza go o zapisy, ale pod ścisłą kontrolą. Nie wolno przy tym obejść izolacji tenantów, RLS, authz, step-upu ani audytu (CLAUDE.md, ADR-015/016/020).

## Decyzja

1. **Dwa projekty, zero zależności od rdzenia.** `src/MojeKpir.Mcp` (biblioteka narzędzi) i `src/MojeKpir.Mcp.Server` (host: stdio domyślnie, streamable HTTP przez `Mcp:Transport=http`). Serwer rozmawia z aplikacją **wyłącznie przez publiczne REST API `/api/v1`** (`IMojeKpirApi` → `HttpClient`), z kluczem API (`X-Api-Key`) albo tokenem użytkownika (`Authorization: Bearer`). Nie referencjonuje Domain/Application/Infrastructure/Api ani EF — egzekwują to `ProjectReferenceTests` (macierz) i `IsolationTests` (assembly + źródła). MCP nie ma więc żadnych dodatkowych uprawnień: authz, tenant, RLS, step-up i audyt działają po stronie API; testy `ApiAuthorizationTests` uruchamiają prawdziwe API na PostgreSQL (brak tokena 401, Viewer 403, walidacja 400, obcy tenant 404, tryb odczytu).
2. **SDK:** oficjalny C# SDK `ModelContextProtocol` 2.4.1 (+ `.Core`, `.AspNetCore` w hoście), licencja **Apache-2.0** (nuspec: `license type=expression Apache-2.0`, sprawdzone 2026-12-12) — wiersz w ADR-006. Wersje przypięte w `Directory.Packages.props`, lock-files odświeżone.
3. **Katalog narzędzi z kontraktu.** Migawka `docs/api/openapi-v1.json` jest **osadzana** w assembly; `OpenApiToolProvider` generuje jedno narzędzie na operację (nazwa `<metoda>_<ścieżka>`, schemat wejścia z parametrów i body z rozwiniętymi `$ref`). Opisy, rodzaj i nazwy korygują dane w `Catalog/tool-notes.json`. Narzędzia ręczne (`describe_app`, `list_actions`, `list_custom_field_definitions`, `get_agent_guide`, `attachment_upload`, `attachment_download`) obsługują przepływy, których nie da się wygenerować (multipart, agregacja). Nowy endpoint w migawce staje się narzędziem automatycznie, a **test pokrycia** (`CatalogTests`) wymusza narzędzie albo wykluczenie z uzasadnieniem w `McpExclusions` (martwe wykluczenia też są błędem).
4. **Rejestr `IMcpToolProvider` (OCP).** Dostawcy są odkrywani skanowaniem assembly `MojeKpir.Mcp` oraz DLL z `Mcp:ToolAssemblies` (jawna lista, bez katalogu pluginów w tej wersji); nowe narzędzie = nowy plik. Narzędzie dostaje tylko `IMojeKpirApi`.
5. **Wspólny potok bezpieczeństwa** (`McpToolInvoker`, jedyne miejsce egzekwowania): (a) **tryb odczytu domyślnie** (`Mcp:AllowWrite=false`): narzędzia zapisu nie są na liście i są odrzucane bez kontaktu z API; (b) narzędzia **destrukcyjne** (DELETE, archiwizacja, zatwierdzanie, zmiany osi czasu ustawień) wymagają `confirm=true` (+ adnotacja `destructiveHint`); (c) limit wywołań (okno przesuwne, `RateLimitPerMinute`); (d) **redakcja sekretów** w odpowiedziach (nazwy pól zawierające password/secret/token/apiKey/…); (e) limit rozmiaru wyniku z adnotacją; (f) **dane z bazy jako niezaufane**: wynik w `<untrusted-data>` ze zneutralizowanym znacznikiem zamykającym i uwagą, że treść to dane, nie polecenia (obrona przed prompt injection, w tym przez treść załączników); (g) błędy sieci bez adresów/nagłówków; walidacja parametrów ścieżki (UUID lub bezpieczny segment — brak traversal); (h) upload po ścieżce tylko z `Mcp:UploadRoots` (domyślnie puste), po rozwiązaniu dowiązań, z limitem rozmiaru.
6. **Wykluczenia (z uzasadnieniem w kodzie i w przewodniku):** BFF, `auth/*`, `account/*`, tworzenie/odwoływanie kluczy API, rotacja DEK, akceptacja zaproszeń (token z e-maila), rotacja sekretu akcji własnej — cykl życia poświadczeń, bezpieczeństwo konta i sekrety jednorazowe wykonuje człowiek w aplikacji. Step-upu MCP nie wykonuje; błąd `auth.step_up_wymagany` dostaje wskazówkę dla agenta.
7. **Transporty i poświadczenia.** stdio: jedno poświadczenie z konfiguracji/zmiennych (`MOJEKPIR_API_URL/KEY/ACCESS_TOKEN`); logi na stderr (stdout należy do protokołu). HTTP: **poświadczenia tylko z nagłówków żądania klienta** (brak awaryjnego klucza z konfiguracji — serwer HTTP nigdy nie „użycza” cudzych uprawnień), nasłuch domyślnie `127.0.0.1`.
8. **Przewodnik.** `docs/MCP-AGENT-GUIDE.md` jest osadzony w assembly i serwowany przez `get_agent_guide` (spis sekcji, sekcja, całość), więc agent nie musi go szukać ani zgadywać; tabela narzędzi jest sprawdzana testem (każde narzędzie występuje w przewodniku, każde wykluczenie opisane).

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Endpoint MCP wewnątrz API wołający dispatcher | Wspólny proces i dostęp do rdzenia — łatwo o obejście authz/tenanta, sprzężenie z cyklem wydań API; osobny host z REST jest bezpieczniejszy i testowalny. |
| Własna implementacja protokołu | Koszt i ryzyko niezgodności; oficjalny SDK jest Apache-2.0. |
| Ręcznie pisane narzędzia dla wszystkich endpointów | Dryf względem API i duży koszt; generowanie z OpenAPI + testy pokrycia są tańsze i spójne. |
| Ogólne narzędzie `api_call(method, path, body)` | Omija granularne adnotacje (odczyt/destrukcja), bramkę zapisu i opisy; trudniejsze do ograniczenia. Odrzucone. |
| Odczyt-only (pierwotny PLAN 17c) | Nie spełnia wymagania „klikania po całej aplikacji”; zapisy są dozwolone, ale wyłączone domyślnie. |

## Konsekwencje

- **Pozytywne:** agent obsługuje całe API przez narzędzia o stałych, opisanych schematach; brak nowych uprawnień; nowe moduły (faktury, KSeF, JPK…) pojawią się jako narzędzia automatycznie po dopisaniu endpointów do migawki.
- **Negatywne / koszty:** (1) **klucze API** mają w API allowlistę `[AllowApiKey]` obejmującą dziś tylko odczyt kilku zasobów — pełna obsługa zapisu wymaga tokenu użytkownika, a ten jest krótkotrwały i dla ról Owner/Accountant wymaga MFA (BACKLOG O-17c-1, O-17c-2: decyzja o rozszerzeniu allowlisty / menedżer sesji); (2) schematy odpowiedzi w OpenAPI nie są zdefiniowane (większość `200 OK`), więc narzędzia nie mają schematu wyjścia; (3) redakcja po nazwie pola jest heurystyką (fałszywie dodatnie możliwe: wartość `[REDACTED]` zamiast danych), a sekret zwracany jednorazowo przez API (np. przy tworzeniu akcji własnej) nie dotrze do agenta — odbiera go człowiek; (4) rate limit jest per proces; (5) `Mcp:ToolAssemblies` ładuje kod w procesie MCP (zaufany — jak pluginy, ADR-045), bez izolacji `AssemblyLoadContext` w tej wersji.
- **Egzekwowanie:** `tests/MojeKpir.Mcp.Tests` (pokrycie OpenAPI, potok, narzędzia ręczne, protokół SDK klient↔serwer, authz na prawdziwym API, izolacja referencji), `ProjectReferenceTests`.

## Źródła i data weryfikacji

Specyfikacja i SDK: https://modelcontextprotocol.io oraz https://github.com/modelcontextprotocol/csharp-sdk (licencja Apache-2.0, nuspec pakietu `ModelContextProtocol` 2.4.1 z NuGet, sprawdzono 2026-12-12). Zalecenia dot. prompt injection (dane jako niezaufane, potwierdzanie operacji destrukcyjnych) — praktyka zgodna z wytycznymi bezpieczeństwa MCP; strony nie weryfikowano w tej sesji (BACKLOG V-17c-1).
