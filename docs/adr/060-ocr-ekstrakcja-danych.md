# ADR-060: OCR i ekstrakcja danych z dokumentów (17a, wariant bez LLM)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 17a (opcjonalny moduł `Ocr`)
- **Decydujący:** właściciel projektu

## Kontekst

SPEC 8.17 / PLAN 17a: odczyt danych z faktur w PDF i skanach. Port `ILlmClient` nie istnieje, więc ten ADR obejmuje wyłącznie część deterministyczną; wariant z modelem językowym dojdzie jako nowy `IDocumentExtractor` bez zmian rdzenia. Moduł nigdy niczego nie księguje — tworzy **propozycje**, które akceptuje człowiek.

## Decyzja

1. **Porty (Application/Ocr):** `IOcrEngine` (plik → `TekstDokumentu`: linie z segmentami i znormalizowanym regionem 0..1) oraz `IDocumentExtractor` (tekst → `SzkicDokumentu`). Rejestry `RejestrSilnikowOcr`/`RejestrEkstraktorowOcr` wykrywają implementacje skanem assembly (także z pluginów). Nowy silnik/ekstraktor = nowy plik.
2. **Silniki:** `pdf-tekst` (PdfPig 0.1.16, Apache-2.0; warstwa tekstowa, bez rasteryzacji) oraz `tesseract` (CLI uruchamiane bez powłoki, `ArgumentList`, wyczyszczone środowisko, katalog tymczasowy 0700 usuwany po użyciu, whitelist języka, limit rozmiaru/wymiarów obrazu, timeout z zabiciem drzewa procesów; ścieżka `Ocr:Tesseract:Path`, brak = silnik wyłączony). Skan w PDF bez warstwy tekstowej → błąd `ocr.brak_warstwy_tekstowej` (BACKLOG O-17a-1).
3. **Ekstraktor regułowy `reguly-pl`:** numer faktury, data wystawienia, sprzedawca/nabywca (nazwa, NIP z sumą kontrolną przez VO `Nip`), waluta, netto/VAT/brutto jako teksty dziesiętne (`decimal`, bez `double`), IBAN (MOD-97). Każde pole: pewność 0–1, region źródłowy, fragment. Kontrola spójności netto+VAT=brutto daje ostrzeżenie, nie korektę. Wyrażenia regularne mają timeouty.
4. **Przepływ:** `POST /api/v1/ocr/zadania` (202, zadanie `ZadanieOcr` + zdarzenie `ocr.job-requested` w outboxie) → worker (handler zdarzenia) czyta załącznik przez `ZalacznikiContent`, uruchamia silnik i ekstraktory → `GET /ocr/zadania/{id}` zwraca szkic → `POST .../akceptuj` (poprawione pola; opcjonalnie powiązanie/utworzenie/aktualizacja kontrahenta po NIP przez istniejące komendy kontrahenta z deduplikacją) albo `.../odrzuc`. Szkic dokumentu jest zapisem JSON (`SzkicDokumentu`) pod przyszły etap 05c — brak innych skutków księgowych.
5. **Bezpieczeństwo:** zawartość pliku jest niezaufana; limity (`Ocr:MaksRozmiarBajtow` 10 MiB, `MaksStron`, `MaksLinii`, `TimeoutSekundy`, `MaksOtwartychZadan`); wynik szyfrowany kopertowo (`IFieldEncryptor`, cel `ocr-wynik`, `IReencryptable`) i uwzględniony w backupie; retencja `Ocr:RetencjaDni` (zadanie cykliczne czyści wynik, rola aplikacji nie ma DELETE); tabela `ocr_zadania` z RLS; audyt przez zdarzenia domenowe. Brak ruchu sieciowego z modułu (Tesseract lokalnie; zalecane odcięcie sieci kontenera).
6. **Uprawnienia:** `ocr.odczyt`, `ocr.zlec`, `ocr.akceptuj`. Klucze API/MCP: tylko zlecenie i odczyt (allowlista); akceptacja i odrzucenie wyłącznie człowiek (wykluczenia MCP z uzasadnieniem).
7. **SPA:** akcja „Odczytaj dane” przy załączniku (PDF/PNG/JPEG), formularz przeglądu z podświetleniem pewności (wysoka/średnia/niska/ręczna/brak), ostrzeżenia, wybór roli kontrahenta i trybu.
8. **Licencje (ADR-006):** PdfPig Apache-2.0 (zależność Infrastructure); Tesseract Apache-2.0 (zewnętrzne narzędzie opcjonalne, nie redystrybuowane).

## Konsekwencje

- Jakość reguł zależy od układu faktury; niska pewność jest widoczna w UI, a człowiek zawsze zatwierdza.
- Skany PDF wymagają rasteryzacji (poza zakresem; O-17a-1). Wariant LLM po powstaniu `ILlmClient` (O-17a-2) — treść dokumentu jako dane niezaufane, wyjście tylko JSON walidowany schematem.
