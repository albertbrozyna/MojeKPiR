# ADR-065: Lokalny agent AI z planem, zatwierdzaniem krok po kroku i potwierdzeniem zapisu

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 29
- **Decydujący:** właściciel projektu

## Kontekst

Właściciel chce lokalnego agenta (na serwerze), który wykonuje polecenia w języku naturalnym przez katalog narzędzi MCP (ADR-052), ale tylko po zatwierdzeniu przez człowieka, jako ten użytkownik i z możliwością cofnięcia. Model językowy jest niezaufany: jego odpowiedzi i treść danych (nazwy kontrahentów, opisy) mogą zawierać prompt injection.

## Decyzja

1. **Przepływ.** Polecenie → agent może swobodnie wołać narzędzia ODCZYTU → `propose_plan` tworzy numerowany plan (każdy krok pisemny: narzędzie, argumenty, oczekiwany skutek). Na tym etapie NIC nie jest zapisywane. Użytkownik zatwierdza cały plan lub wybrane kroki, edytuje argumenty kroku albo anuluje. Wykonanie przechodzi tylko zatwierdzone kroki, jako zalogowany użytkownik, z kluczem `Idempotency-Key` na krok, i zatrzymuje się na pierwszym błędzie. Po wykonaniu sesja ma status `OczekujePotwierdzenia`; zmiany są „zapisane, ale niepotwierdzone”. **Potwierdź** je zamyka, **Odrzuć** uruchamia kompensację.
2. **Brak długich transakcji (pre-image + dziennik kompensat).** Każdy krok to zwykłe wywołanie REST w osobnej, krótkiej transakcji, więc zmiany są trwałe od razu. Przed krokiem zapisującym kompensator (`IAgentCompensator`, rejestr per klucz operacji np. `POST /kontrahenci`) rejestruje obraz sprzed (GET) i planuje wywołanie odwracające (archiwizacja utworzonego zasobu, PUT z obrazem sprzed itd.). Dziennik (obraz sprzed, kompensata, status kroku) leży w zaszyfrowanym planie sesji i jest utrwalany po każdym kroku (`ZapiszPostepAgenta`). Odrzucenie wykonuje kompensaty w odwrotnej kolejności i raportuje dokładnie, czego nie dało się cofnąć (brak kompensatora, błąd, zmiana przez kogoś innego — dryf nie jest wykrywany, BACKLOG O-29-1). Odrzucone/niecofalne kroki są jawnie wymienione w raporcie.
3. **Sesje oczekujące na potwierdzenie nie wygasają automatycznie** i nie są cofane automatycznie (decyzja należy do człowieka); retencja usuwa tylko sesje w stanach końcowych/nieaktywne (`Agent:RetentionDays`, domyślnie 30).
4. **Model nigdy nie zatwierdza.** LLM widzi trzy metawyzwania: `find_tools`, `call_read_tool` (tylko odczyt) i `propose_plan`. Zatwierdzenie istnieje wyłącznie w uwierzytelnionych endpointach użytkownika (`/api/v1/agent/...`); model nie ma narzędzia ani parametru, który to robi (test: prompt injection w danych nie zatwierdza ani nie wykonuje).
5. **Plan jest weryfikowany po stronie serwera**: nazwa narzędzia i argumenty względem katalogu (schemat, `confirm` zabronione), uprawnienia użytkownika przy każdym kroku (zwykły pipeline `[RequiresPermission]` — agent woła publiczne REST jako użytkownik, więc ma dokładnie jego uprawnienia, step-up/MFA nadal obowiązują), a plan ma skrót SHA-256 liczony po kanonicznym zapisie; skrót jest sprawdzany przy zatwierdzeniu i wykonaniu, a plan jest przechowywany zaszyfrowany z wiązaniem AAD do firmy i sesji (podmiana szyfrogramu → plan naruszony, nie wykonuje się).
6. **Narzędzia niedostępne dla automatu:** destrukcyjne (`McpToolKind.Destructive`), wymagające step-up oraz wyłączone z MCP (`McpExclusions`, w tym `/agent/**`, załączniki) trafiają do planu wyłącznie jako krok „wykonaj ręcznie” — nigdy nie są auto-wykonywane.
7. **Port `ILlmClient`.** Domyślny adapter: Ollama (lokalny, `/api/chat`). Opcjonalny adapter Anthropic (`Agent:Provider=Anthropic`, klucz tylko z konfiguracji/sekretów, domyślnie wyłączony) — wysyła rozmowę i wyniki narzędzi do zewnętrznego dostawcy; patrz uwaga o prywatności w docs/AGENT.md. Pętla narzędzi ma twarde limity: wywołania LLM, wywołania narzędzi, tokeny na turę, czas ściany, długość wyniku narzędzia i liczba kroków planu. Wyniki narzędzi są maskowane (`OutputGuard`) i opakowywane jako niezaufane dane.
8. **Sesje:** agregat `SesjaAgenta` (tabela `agent_sesje`, RLS po tenancie, dostęp tylko właściciela sesji; cudza sesja → 404), transkrypt i plan szyfrowane kopertowo, re-szyfrowanie po rotacji DEK (`IReencryptable`), wyłączona z backupu (osobiste, krótkotrwałe). Limity: sesje na użytkownika i żądania na minutę (`Agent:RateLimitPerMinute`). Cały moduł za flagą `Agent:Enabled=false` (domyślnie; 404 `agent.wylaczony`).
9. **Audyt z kanałem agenta:** agent woła REST z nagłówkiem `User-Agent: MojeKpir-Agent/1.0 (sesja=<id>)`, który trafia do audytu każdej zmiany, więc zmiana wykonana przez agenta jest odróżnialna od wykonanej ręcznie i powiązana z sesją.
10. **Uprawnienie** `agent.uzywaj` (nowe, osobne od uprawnień do danych). Endpointy `/api/v1/agent`: `status`, `sesje` (POST/GET/GET id/DELETE), `sesje/{id}/wiadomosci`, `plan/kroki/{n}` (edycja), `zatwierdz`, `wykonaj`, `wykonanie`, `potwierdz`, `odrzuc`, `anuluj`. Każdy endpoint przechodzi przez dyspozytor (uprawnienie egzekwują behawiory, nie metadane trasy).
11. **Struktura kodu.** Reguły architektury zabraniają `System.Text.Json` w Application i handlerów w Infrastructure/Api, a agent potrzebuje JSON (plan, transkrypt, klienci LLM). Dlatego moduł to osobny assembly `MojeKpir.Agent` (zależny tylko od Application/Domain), dołączony do `ModuleCatalog` w `Program.cs` (handlery, walidatory, joby i providery skanowane jak w pluginach). Port repozytorium i cele szyfrowania są w Application, implementacja EF w Infrastructure, endpointy i adapter REST (`AgentRestClient`) w Api (Api → `MojeKpir.Mcp` dla wspólnego katalogu narzędzi). Nowy kompensator = nowa klasa `IAgentCompensator` (także w pluginie).
12. **Wykonanie synchroniczne** w żądaniu `wykonaj` (z limitem czasu); postęp jest utrwalany po każdym kroku, a `GET wykonanie` pozwala odczytać stan po zerwaniu połączenia. SSE/wykonanie w tle → BACKLOG O-29-2.

## Konsekwencje

- Zalety: człowiek zawsze decyduje; brak długich transakcji i blokad; zmiany odróżnialne w audycie; model lokalny domyślnie.
- Wady: „zapisane, ale niepotwierdzone” oznacza, że inni użytkownicy widzą zmiany przed potwierdzeniem; kompensacja jest best-effort (bez wykrywania dryfu, tylko kontrahenci mają kompensatory w pierwszej wersji); jakość planów zależy od modelu.
- Alternatywy odrzucone: jedna długa transakcja DB (blokady, nie przeżywa restartu, niedopuszczalna dla wielu żądań REST); wykonywanie bez planu (brak kontroli); zatwierdzanie przez model.

## Źródła

ADR-052 (MCP), ADR-044/047/053, docs/MCP-AGENT-GUIDE.md. Wytyczne OWASP dla aplikacji LLM (prompt injection, nadmierne uprawnienia agenta) — uwzględnione w THREAT-MODEL T68–T73.
