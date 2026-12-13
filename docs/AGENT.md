# Agent AI (etap 29, ADR-065)

Lokalny agent wykonuje polecenia w języku naturalnym przez katalog narzędzi MCP, **po zatwierdzeniu planu przez Ciebie**. Domyślnie jest **wyłączony**.

## Jak to działa

1. Piszesz polecenie w panelu **Agent** (menu, wymaga uprawnienia `agent.uzywaj`).
2. Agent czyta dane (narzędzia tylko do odczytu) i proponuje numerowany plan: narzędzie, argumenty i skutek każdego kroku. Nic nie jest jeszcze zapisane.
3. Zatwierdzasz cały plan albo wybrane kroki (możesz edytować argumenty kroku), lub anulujesz.
4. Agent wykonuje zatwierdzone kroki jako Ty (te same uprawnienia, step-up/MFA nadal obowiązują), zatrzymując się na pierwszym błędzie.
5. Dostajesz podsumowanie. Zmiany są zapisane, ale **oczekują potwierdzenia**: **Potwierdź** je zamyka, **Odrzuć** cofa (przywrócenie wartości sprzed, archiwizacja utworzonych zasobów) i raportuje, czego nie dało się cofnąć.

Kroki destrukcyjne, wymagające step-up i wyłączone z MCP agent tylko opisuje jako „wykonaj ręcznie” — nigdy ich nie uruchamia.

## Włączenie i konfiguracja

Klucze w sekcji `Agent` (zmienne środowiskowe `Agent__Klucz`):

| Klucz | Domyślnie | Opis |
|---|---|---|
| `Enabled` | `false` | Włącza moduł (wyłączony: endpointy zwracają 404 `agent.wylaczony`, a panel pokazuje „agent wyłączony”). |
| `Provider` | `Ollama` | `Ollama` (lokalny) albo `Anthropic` (zewnętrzny, patrz prywatność). |
| `Ollama:BaseUrl` / `Model` / `NumCtx` / `TimeoutSeconds` | `http://localhost:11434` / `qwen2.5:14b-instruct` | Adres i model Ollamy. W compose: profil `ollama`. |
| `Anthropic:ApiKey` / `Model` / `BaseUrl` | puste | Klucz wyłącznie z konfiguracji/sekretów; bez klucza i modelu adapter nie startuje. |
| `ApiBaseUrl` | adres pętli zwrotnej | Adres publicznego API, które woła agent (jako użytkownik). Za proxy z przekierowaniem HTTPS wskaż adres wewnętrzny bez przekierowania. |
| `MaxLlmCalls` / `MaxToolCalls` / `MaxTokensPerTurn` / `MaxOutputTokens` / `MaxWallTimeSeconds` | 10 / 12 / 60000 / 2048 / 180 | Twarde limity pętli. |
| `MaxPlanSteps` / `MaxMessageChars` / `MaxToolResultChars` / `MaxHistoryMessages` | 20 / 4000 / 12000 / 30 | Limity rozmiaru. |
| `RateLimitPerMinute` / `MaxSessionsPerUser` | 20 / 100 | Limity na użytkownika. |
| `RetentionDays` | 30 | Usuwanie nieaktywnych sesji w stanach końcowych (oczekujące na potwierdzenie nigdy nie znikają automatycznie). |
| `ExcludedTools` | `attachment_upload`, `attachment_download` | Narzędzia niedostępne dla agenta. |

Uprawnienie `agent.uzywaj` nadaj roli w ustawieniach firmy; nie wchodzi w skład uprawnień do danych. (Moduł jest osobnym assembly, więc nie figuruje w generowanym `docs/PERMISSIONS.md` rdzenia.)

## Modele Ollama (propozycje, bez gwarancji jakości)

Potrzebny model z obsługą wywołań narzędzi (tool calling). Sprawdzone kierunki: `qwen2.5:14b-instruct` (domyślny, ok. 9 GB), `qwen2.5:7b-instruct` (słabszy sprzęt), `llama3.1:8b`, `mistral-nemo`. Mniejsze modele częściej błędnie układają argumenty — plan i tak jest walidowany po stronie serwera i pokazywany Tobie przed zapisem. Uruchomienie: `docker compose --profile ollama up -d`, potem `ollama pull <model>`.

## Prywatność

- **Ollama (domyślnie):** wszystko zostaje na Twoim serwerze.
- **Anthropic (opcjonalnie, wyłączone domyślnie):** treść rozmowy i **wyniki narzędzi (dane księgowe: kontrahenci, kwoty, numery dokumentów — po maskowaniu pól wrażliwych)** są wysyłane do zewnętrznego dostawcy. Włączaj świadomie, po ocenie zgodności z RODO i umową powierzenia; klucz tylko w sekretach, nigdy w repo/logach.
- Transkrypt i plan sesji są szyfrowane kopertowo w bazie (klucz firmy), dostępne tylko właścicielowi sesji, podlegają retencji i nie wchodzą do backupu.

## Model bezpieczeństwa

- Model nie może zatwierdzać: zatwierdzenie i wykonanie to wyłącznie uwierzytelnione endpointy użytkownika.
- Agent nie ma uprawnień ponad użytkownika: woła publiczne REST jego poświadczeniami; plan jest ponownie walidowany względem katalogu i uprawnień przy zatwierdzeniu i wykonaniu; zmiana planu (skrót SHA-256) unieważnia zatwierdzenie.
- Wyniki narzędzi są traktowane jako niezaufane dane (opakowanie, maskowanie, limit długości); polecenia zapisane w danych nie są wykonywane.
- Audyt: każda zmiana ma w śladzie kanał agenta i identyfikator sesji (`User-Agent: MojeKpir-Agent/1.0 (sesja=<id>)`).
- Wykonanie bez długich transakcji; cofanie to kompensacja best-effort (nie wykrywa zmian dokonanych przez innych po kroku agenta). Dziś kompensowalni są kontrahenci (utworzenie, edycja, przywrócenie, dodanie rachunku); pozostałe zapisy wykonaj świadomie — odrzucenie raportuje „nie cofnięto”. Nowy kompensator = nowa klasa `IAgentCompensator`.
- Pełne uzasadnienie: ADR-065; zagrożenia: THREAT-MODEL T68–T73.
