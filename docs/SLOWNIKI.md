# Słowniki własne (ADR-068)

Słownik to lista wartości do wyboru (np. branże, statusy, kategorie) zarządzana przez użytkownika w **Ustawienia → Słowniki** (`/ustawienia/slowniki`) albo przez API. Słowniki są per firma (izolacja RLS), wielojęzyczne i rozszerzalne pluginami.

## Model

- **Słownik:** `kod` (małe litery, cyfry, `_ . -`; unikalny w firmie, **niezmienny**), `nazwa` (tekst domyślny) + `nazwaTlumaczenia` (`{"en":"…"}`), `opis`, `aktywny`.
- **Pozycja:** `kod` (niezmienny), `etykieta` + `etykietaTlumaczenia`, `kolejnosc`, `aktywna`, opcjonalnie `kolor` (`#rrggbb`) i `wartosc` (wartość pomocnicza, np. kod księgowy).
- Pozycji **nie usuwa się** — dezaktywacja ukrywa ją z list wyboru, a zapisane wartości pozostają poprawne.

## API (`slowniki.odczyt` / `slowniki.edycja`)

| Metoda | Trasa | Opis |
|---|---|---|
| GET | `/api/v1/slowniki?q=&aktywne=&wbudowane=` | lista słowników firmy i wbudowanych |
| POST | `/api/v1/slowniki` | utworzenie (`kod`, `nazwa`, `nazwaTlumaczenia`, `opis`) |
| GET/PUT | `/api/v1/slowniki/{id}` | szczegóły z `_actions` / zmiana (bez kodu) |
| POST | `/api/v1/slowniki/{id}/dezaktywuj`, `/aktywuj` | stan słownika |
| GET | `/api/v1/slowniki/{id}/historia` | wpisy audytu |
| POST | `/api/v1/slowniki/{id}/pozycje` | dodanie pozycji (na końcu) |
| PUT | `/api/v1/slowniki/{id}/pozycje/{kodPozycji}` | zmiana etykiety, tłumaczeń, koloru, wartości |
| POST | `/api/v1/slowniki/{id}/pozycje/{kodPozycji}/dezaktywuj`, `/aktywuj` | stan pozycji |
| PUT | `/api/v1/slowniki/{id}/kolejnosc` | `{"kody":[…]}` — pełna lista kodów pozycji |
| GET | `/api/v1/slowniki/{kod}/pozycje?wszystkie=` | pozycje (domyślnie tylko aktywne) z etykietą w języku żądania — dla list wyboru |
| GET | `/api/v1/slowniki/metadane-formularza`, `/metadane-listy` | metadane UI (układy `slownik.formularz`, `slownik.lista`) |

## Pole własne „wybór ze słownika”

Definicja pola: `{"typ":"slownik","opcje":{"slownik":"branze"}}`. Wartość to kod aktywnej pozycji (wielkość liter normalizowana), filtr `polaWlasne.klucz=kod`. W formularzach SPA pole renderuje `mkp-pole-slownik` (opcje z endpointu pozycji; dezaktywowana pozycja jest widoczna tylko jako bieżąca wartość).

## Słownik wbudowany z modułu lub pluginu

Nowa klasa w assembly modułu/pluginu (wykrywana automatycznie):

```csharp
public sealed class MojeSlowniki : ISlownikZrodlo
{
    public IEnumerable<SlownikWbudowany> Slowniki =>
    [
        new("priorytety", "plugin.priorytety.nazwa",
        [
            new("niski", "plugin.priorytety.niski", Kolor: "#2e7d32"),
            new("wysoki", """{"pl":"Wysoki","en":"High"}""", Kolor: "#c62828"),
        ]),
    ];
}
```

Nazwy i etykiety mogą być kluczem katalogu tłumaczeń, JSON-em `{"pl":"…","en":"…"}` albo zwykłym tekstem. Słownik wbudowany jest tylko do odczytu, a jego kod jest zarezerwowany (firma nie utworzy słownika o tym kodzie). Z kodu słowniki są dostępne przez `RejestrSlownikow` (`ZnajdzAsync`, `CzyAktywnaPozycjaAsync`).
