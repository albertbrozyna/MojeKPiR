# ADR-022: Firma — osie czasu ustawień podatkowych

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-28
- **Etap:** 03b

## Decyzja

- Profil firmy (`Firma`, Id = TenantId) i ustawienia podatkowe to osobne byty: ustawienia leżą w jednej tabeli `firma_ustawienia(rodzaj, obowiazuje_od, wartosc)` z dyskryminatorem `RodzajUstawienia` (forma opodatkowania, status VAT, okres VAT, kasowy VAT, okres zaliczek PIT, metoda kosztów).
- Oś czasu jest **append-only** (trigger w bazie): nowy wpis musi mieć datę późniejszą niż ostatni wpis tego rodzaju i nie wcześniejszą niż data rozpoczęcia ewidencji. Korekta błędnego wpisu = wpis z późniejszą datą (spójne z zasadą księgowości append-only). `NaDzien(d)` zwraca wpis o największej dacie ≤ d.
- Wartości ustawień są zamkniętymi słownikami modelu (nie regułami podatkowymi). Ryczałt był odrzucany do etapu 16a; teraz jest dostępny, a wyłącza go `Firmy:RyczaltDostepny=false` (ADR-038).
- Rejestr `IUstawienieFirmyGuard` pozwala modułom (np. KPiR — „okres zamknięty”) dołożyć kontrolę bez edycji kodu Firmy.
- Profil powstaje przy pierwszym `PUT /firma` (leniwie), nie przez konsumenta `TenantUtworzony`; do tego czasu `GET /firma` zwraca szkic z nazwą z rejestru tenantów.
- NIP firmy jest niezmienny po ustawieniu (zmiana NIP = nowy podmiot). Reguła „po zatwierdzeniu pierwszego dokumentu” zostanie zaostrzona w 05a.

## Konsekwencje

- Reguły podatkowe (kiedy zmiana formy jest dopuszczalna) nie są tu zakodowane — walidacja w 09b/16 po weryfikacji źródeł (V-08/V-14).
- Współbieżność profilu: token `xmin` (409); `If-Match` do rozważenia w F2.
