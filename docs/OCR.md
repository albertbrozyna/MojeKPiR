# Odczyt danych z dokumentów (OCR) — instalacja i prywatność

Moduł `Ocr` (ADR-060) czyta załączniki (PDF, PNG, JPEG) i tworzy **szkic** danych faktury: numer, data, sprzedawca/nabywca (nazwa, NIP), waluta, netto/VAT/brutto, IBAN. Szkic jest propozycją — dopiero akceptacja człowieka zapisuje wynik (i opcjonalnie kontrahenta). Nic nie jest księgowane.

## Silniki

| Silnik | Wejście | Wymaga |
|---|---|---|
| `pdf-tekst` | PDF z warstwą tekstową | nic (biblioteka PdfPig) |
| `tesseract` | PNG, JPEG | zainstalowany Tesseract 5 + dane języka |

PDF-skan bez warstwy tekstowej kończy się błędem `ocr.brak_warstwy_tekstowej` — wgraj go jako obraz PNG/JPEG (rasteryzacja PDF: BACKLOG O-17a-1).

## Instalacja Tesseract

Debian/Ubuntu: `apt install tesseract-ocr tesseract-ocr-pol`. Windows/macOS: instalator UB Mannheim / `brew install tesseract tesseract-lang`. Sprawdź: `tesseract --list-langs` (musi zawierać `pol`).

Konfiguracja (`appsettings` lub zmienne `Ocr__...`):

```
Ocr:Wlaczony=true
Ocr:Tesseract:Path=/usr/bin/tesseract
Ocr:Jezyk=pol            # np. pol+eng
Ocr:MaksRozmiarBajtow=10485760
Ocr:MaksStron=20
Ocr:TimeoutSekundy=60
Ocr:RetencjaDni=30       # po tym czasie wynik zadania jest czyszczony
Ocr:MaksOtwartychZadan=20
```

Bez `Ocr:Tesseract:Path` działa wyłącznie `pdf-tekst`. `GET /api/v1/ocr/mozliwosci` pokazuje dostępne silniki.

## Prywatność i bezpieczeństwo

- Przetwarzanie lokalne: moduł nie wysyła danych do żadnej usługi zewnętrznej. Zalecane uruchamianie bez dostępu do sieci.
- Treść pliku jest traktowana jako niezaufana: limity rozmiaru/stron/linii, timeouty, proces Tesseract bez powłoki, z czystym środowiskiem i w prywatnym katalogu tymczasowym usuwanym po użyciu.
- Wynik jest szyfrowany kopertowo, objęty RLS i kopią zapasową; po okresie retencji czyszczony.
- Akceptacja/odrzucenie szkicu: tylko zalogowany człowiek (uprawnienie `ocr.akceptuj`); klucze API i agent MCP mogą zlecać odczyt i czytać szkic.

## Rozszerzanie

Nowy silnik = klasa `IOcrEngine`, nowy ekstraktor = klasa `IDocumentExtractor` (także w pluginie `plugins/`); wykrywane skanem assembly, bez zmian rdzenia.
