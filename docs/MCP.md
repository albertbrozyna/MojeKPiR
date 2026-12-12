# Serwer MCP — krótka instrukcja

Pozwala agentowi AI (Claude Desktop, Claude Code, inne klienty MCP) obsługiwać aplikację przez narzędzia. Serwer wywołuje wyłącznie publiczne REST API, więc obowiązują te same uprawnienia, izolacja firm, audyt i step-up co w aplikacji; **niczego nie omija**. Decyzje: [ADR-052](adr/052-serwer-mcp.md). Pełny przewodnik dla agenta (narzędzia, przepływy, błędy): [MCP-AGENT-GUIDE.md](MCP-AGENT-GUIDE.md).

## Uruchomienie

```bash
dotnet build -c Release src/MojeKpir.Mcp.Server
export MOJEKPIR_API_URL=http://localhost:8080      # adres działającego API
export MOJEKPIR_API_KEY=mkp_...                     # klucz API (tylko odczyt wybranych zasobów) ...
# albo: export MOJEKPIR_ACCESS_TOKEN=eyJ...         # ... token użytkownika (pełny zakres roli)
dotnet src/MojeKpir.Mcp.Server/bin/Release/net10.0/MojeKpir.Mcp.Server.dll          # stdio
dotnet .../MojeKpir.Mcp.Server.dll --Mcp:Transport=http                              # HTTP: http://127.0.0.1:5290/mcp
```

Klient MCP zwykle uruchamia serwer sam — fragmenty konfiguracji Claude Desktop/Claude Code są w przewodniku (sekcja „Konfiguracja serwera”).

## Najważniejsze

- **Domyślnie tylko odczyt.** Zapisy: `Mcp__AllowWrite=true` (lub `--Mcp:AllowWrite=true`). Operacje trudne do cofnięcia wymagają dodatkowo `confirm=true`.
- **Klucz API** dziś obejmuje wyłącznie odczyt kontrahentów, firmy, członków, ról (allowlista API, ADR-020); do zapisów, pól własnych, akcji, załączników, audytu i numeracji potrzebny jest **token użytkownika** (krótkotrwały; role Owner/Accountant wymagają sesji z MFA). Zob. BACKLOG O-17c-1/2.
- **HTTP:** każdy klient przesyła własny `X-Api-Key` lub `Authorization: Bearer`; serwer nie używa klucza z konfiguracji. Nasłuch domyślnie tylko `127.0.0.1` — poza localhost wymagany TLS i uwierzytelnienie na proxy.
- **Dane z bazy to dane niezaufane** (`<untrusted-data>`), sekrety są redagowane, wyniki i liczba wywołań limitowane.
- Opcje (`Mcp:*`): `ApiBaseUrl`, `AllowWrite`, `MaxOutputChars`, `MaxUploadBytes`, `MaxDownloadBytes`, `UploadRoots`, `RateLimitPerMinute`, `RequestTimeoutSeconds`, `DisabledTools`, `ToolAssemblies`, `Transport`, `Urls`.

## Rozszerzanie

Nowe narzędzie = nowy plik z `IMcpToolProvider` (assembly `MojeKpir.Mcp` albo DLL z `Mcp:ToolAssemblies`). Nowy endpoint API staje się narzędziem automatycznie po odświeżeniu migawki `docs/api/openapi-v1.json` (`UPDATE_SNAPSHOTS=1`); test pokrycia wymusza narzędzie albo wykluczenie z uzasadnieniem. Szczegóły: sekcja „Rozszerzanie” w przewodniku.
