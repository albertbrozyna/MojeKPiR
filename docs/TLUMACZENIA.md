# Tłumaczenia (backend) — jak dodać język, klucz i katalog pluginu

Decyzje: [ADR-064](adr/064-tlumaczenia-backend.md). Domyślny język i źródło prawdy: `pl`.

## Jak działa

- Każdy komunikat ma **klucz** = stabilny kod błędu (np. `kontrahent.nie_istnieje`) lub przestrzeń `ui.*`, `email.*`, `permission.*`, `role.*`, `validation.*`.
- Serwer wybiera język: nagłówek `Accept-Language` → preferencja konta → język firmy → `pl`. Brak tłumaczenia: pl, potem sam klucz. Nic nie rzuca wyjątków.
- Kody (`code`), pola maszynowe i kształt odpowiedzi są niezmienne; tłumaczony jest tylko tekst (`title`, `detail`, komunikaty walidacji).
- Z kodu: wstrzyknij `ITranslator` i użyj `T("klucz", ("nazwa", wartość))`; dla błędów `Error.X("kod", "tekst pl").WithArgs(("max", 5))`, a gdy klucz ma być inny niż kod: `.WithKey("klucz")`.

## Składnia szablonu (podzbiór ICU)

`Witaj, {imie}!`, `{n, plural, one {# plik} few {# pliki} many {# plików} other {# pliku}}`, `{plec, select, f {Pani} other {Pan}}`, `{kwota, number}`, `{d, date}`. Dosłowny apostrof: `''`; cudzysłów chroni `{`, `}`, `#` (`'{'`). Argumenty pozycyjne: `{0}`. Liczba mnoga wymaga reguły CLDR dla języka (pl, en, de, cs, uk, ru, fr i in. są wbudowane; nowa reguła = nowa klasa `IPluralRule`); bez reguły działa tylko `other`.

## Dodanie języka

1. Skopiuj `src/MojeKpir.Application/Tlumaczenia/Katalogi/{modul}.pl.json` jako `{modul}.{kod}.json` (kod BCP-47, np. `de`), ustaw `"language"`, `"languageName"`, przetłumacz `messages`; nieprzetłumaczone klucze wpisz w `needsTranslation`.
2. Nic więcej: plik jest osadzany automatycznie, język pojawia się w `GET /api/v1/tlumaczenia/jezyki`.
3. `scripts/i18n-report.sh` pokazuje braki; testy kompletności wymagają pełnego `en` dla modułów zmigrowanych.

## Dodanie klucza

1. Wpis w `{modul}.pl.json` i `{modul}.en.json` (te same nazwy argumentów w obu).
2. W kodzie błąd z kodem = klucz (lub `.WithKey`). Test kompletności sprawdza, że klucz istnieje w pl (albo jest na liście `docs/i18n/niezmigrowane.txt`; po migracji usuń wpis z listy).

## Katalog pluginu

Plik `Tlumaczenia/{nazwa}.{jezyk}.json` w projekcie pluginu i w csproj:

```xml
<EmbeddedResource Include="Tlumaczenia\*.json" WithCulture="false" LogicalName="i18n.%(Filename)%(Extension)" />
```

`WithCulture="false"` jest obowiązkowe (inaczej `.pl.` w nazwie powoduje wrzucenie pliku do assembly satelickiego). Klucze pluginu mają własny prefiks (`hello.*`); kolizja z rdzeniem: wygrywa rdzeń i trafia do diagnostyki. Przykład: `samples/MojeKpir.Plugin.Hello/Tlumaczenia`.

## Nadpisania per firma

`PUT /api/v1/tlumaczenia/nadpisania` (uprawnienie `tlumaczenia.zarzadzanie`, tylko właściciel), lista i eksport `tlumaczenia.odczyt`, import `POST .../nadpisania/import` (tryb `zastap`). Nadpisanie wygrywa z katalogiem tylko w tej firmie; zmiany widoczne po wygaśnięciu cache (`Tlumaczenia:CacheSekundy`).

## Etykiety w metadanych UI

Etykieta pola/sekcji/opcji to klucz (`ui.kontrahent.nazwa`), zwykły tekst lub słownik JSON `{"pl":"Nazwa","en":"Name"}` (`LocalizedText`); serwer zwraca tekst w języku żądania.

## Raport

`scripts/i18n-report.sh` — liczba kluczy per język, braki względem pl, niezmigrowane kody błędów.
