# ADR-045: Pluginy jako osobne DLL z katalogu plugins/ i kontrakt rozszerzeń

- **Status:** Zaproponowany
- **Data:** 2026-12-12
- **Etap:** 28a
- **Decydujący:** właściciel projektu

## Kontekst

Wymaganie właściciela (CLAUDE.md, „Cel produktu i rozszerzalność”): rozszerzać program bez rekompilacji rdzenia, przez osobną bibliotekę z `IModule` ładowaną z katalogu `plugins/`. Istnieje `ModuleCatalog` z `Modules:ExtraAssemblies` (SPEC §9.9) i test w procesie (`MojeKpir.Extensibility.SampleModule`), ale brak: stabilnego kontraktu, manifestu, wersjonowania, izolacji zależności, listy dozwolonych pluginów i weryfikacji integralności. Plugin nie może omijać izolacji tenantów, RLS, authz ani audytu.

## Decyzja

1. **Projekt `src/MojeKpir.Extensions.Abstractions`** (net10, zero referencji do `MojeKpir.*`, tylko `Microsoft.Extensions.*.Abstractions`): `ExtensionContract.Version` (obecnie 1.0; MAJOR = zmiana łamiąca), `IModule`, `PluginManifest` + `ContractVersionRange`. Rdzeń (Application) referencjonuje Abstractions, nie odwrotnie — egzekwuje `ExtensionsAbstractionsTests` i `ProjectReferenceTests`.
2. **`IModule` przeniesiony** do Abstractions z zachowaniem przestrzeni nazw `MojeKpir.Application.Abstractions.Modules` (zgodność źródłowa: sample, szablon `tools/templates`, `ModuleCatalog` bez zmian). Osobne `IPluginModule` odrzucone — drugi interfejs bez różnicy semantycznej.
3. **Manifest `plugin.json`** w katalogu pluginu: `id` (`^[a-z0-9][a-z0-9._-]{0,63}$`), `name`, `version`, `contractVersion {min, max?}`, `entryAssembly` (plik .dll w katalogu), `permissions` (kody, które plugin wolno zdefiniować), `sha256` (opcjonalnie, hash DLL). Nieznane pola = błąd.
4. **`PluginLoader`** (Application, `MojeKpir.Application.Plugins`) czyta `Plugins:Directory` (domyślnie `plugins/` obok aplikacji; podkatalog = plugin). Ładuje wyłącznie pluginy z `Plugins:Allowed` (domyślnie żaden), zgodne z kontraktem (ta sama MAJOR, host ≥ `min`, ≤ `max`), z zgodnym SHA-256 (gdy podany), z unikalnym `id`, zawierające `IModule`, a uprawnienia zdefiniowane przez ich `IPermissionProvider` muszą być zadeklarowane w manifeście. Niepowodzenie jednego pluginu: ostrzeżenie w logu i pominięcie; `Plugins:FailFast=true` → wyjątek przy starcie. Wynik w DI jako `PluginRegistry`.
5. **Izolacja:** osobny `AssemblyLoadContext` na plugin (`PluginLoadContext`, niekolekcjonowalny — ASP.NET Core nie wspiera wyładowania endpointów/DI), zależności pluginu z jego katalogu (`.deps.json`); współdzielone z hostem: `MojeKpir.*`, `Microsoft.*`, `System.*`, FluentValidation, Scrutor i wszystko już załadowane w kontekście domyślnym (jedna tożsamość typów).
6. **Integracja:** `Program.cs` dostaje jeden blok (ładowanie + przekazanie assembly do `ModuleCatalog.Create`); dalej plugin przechodzi tę samą ścieżkę co rdzeń (Scrutor: handlery, walidatory, providery; `IEndpoint`; `IPermissionProvider`). Dlatego handlery pluginu podlegają behaviorom pipeline'u (tenant, `RequiresPermission`, walidacja, audyt), a endpointy konwencji `RequirePermission` i manifestowi bezpieczeństwa.
7. **Testy:** `tests/MojeKpir.Plugins.Tests` (osobny proces — konfiguracja czytana przed zbudowaniem hosta) buduje `samples/MojeKpir.Plugin.Hello` jako osobne DLL (niereferencjonowane przez host) i sprawdza: 401/403/200/400, katalog uprawnień i role, plugin spoza `Allowed` ignorowany, podmieniona DLL odrzucona (SHA-256), niezgodny kontrakt, niezadeklarowane uprawnienia, `FailFast`, regułę „endpoint pluginu ma `RequirePermission`”.

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| Tylko `Modules:ExtraAssemblies` (stan wcześniejszy) | Zero kodu | Brak izolacji zależności, allow-listy, integralności, wersjonowania | Nie spełnia wymagań |
| Domyślny `AssemblyLoadContext` + skanowanie katalogu | Prosto | Konflikty wersji bibliotek pluginów, brak izolacji | Ryzyko konfliktów zależności |
| Kolekcjonowalny ALC (hot unload) | Wyładowanie pluginu | ASP.NET Core trzyma referencje (routing, DI, MVC) — wyładowanie niemożliwe bez restartu | Fałszywa obietnica; restart hosta jest wymagany |
| Osobny proces / IPC / WASM | Silna izolacja | Koszt, brak dostępu do pipeline'u w procesie, pogarsza spójność transakcji | Poza zakresem v1 |
| Nowy `IPluginModule` | Jasna nazwa | Dublowanie `IModule` | Brak różnicy semantycznej |

## Konsekwencje

- **Pozytywne:** rozszerzenie przez skopiowanie folderu + wpis w konfiguracji; stabilny, wersjonowany kontrakt; plugin nie omija authz/tenantów, bo korzysta z tych samych konwencji.
- **Negatywne / koszty:** pluginy są zaufanym kodem w procesie hosta (allow-lista i hash ograniczają źródło, nie sandboxują wykonania); wyładowanie wymaga restartu; plugin buduje się względem `Application`/`Api` (stabilność tych API poza `Extensions.Abstractions` nie jest jeszcze gwarantowana — BACKLOG O-28a-1).
- **Egzekwowanie:** `ExtensionsAbstractionsTests`, `ProjectReferenceTests`, `PluginIntegrationTests`, istniejące testy architektury i manifest bezpieczeństwa.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| .NET: Create a .NET Core application with plugins | https://learn.microsoft.com/dotnet/core/tutorials/creating-app-with-plugin-support | 2026-12-12 | Wzorzec `AssemblyDependencyResolver` + `AssemblyLoadContext`; weryfikacja wiedzy, bez pobierania w tej sesji |
