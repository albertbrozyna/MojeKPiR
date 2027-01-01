# ADR-119: Pulpit z kart (etap 25e)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 25e
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Pulpit był stały: terminy i skróty do modułów. Nie pokazywał zaległych płatności ani wyników, a firma i użytkownik nie mogli go ułożyć po swojemu (O-25-w-2).

## Decyzje

1. **Karta to klasa `IKartaPulpitu`**, wykrywana skanem rdzenia i dodatków. Zwraca ogólną treść (zdanie, pozycje z datą, kwotą i odnośnikiem), więc nowa karta nie wymaga zmian w SPA.
2. **Każda karta ma własne uprawnienie.** Pulpit jako całość go nie ma; bez uprawnienia karty nie ma ani na pulpicie, ani w edytorze. Dlatego `GET /me/pulpit` nie jest dostępny dla kluczy API, które wymagają jawnego uprawnienia.
3. **Układ pulpitu korzysta z mechanizmu układów (ADR-062)**: karta jest kolumną listy. Edytor, układ osobisty i firmowy, historia i przywracanie działają bez nowych tabel. Karta nieznana układowi (np. z nowego dodatku) dochodzi na końcu.
4. **Karta, która się nie policzyła, pokazuje błąd, a reszta działa.** Karta nieobowiązująca firmy (księga przy ryczałcie) znika.
5. **Karta księgi pokazuje przychody i koszty, nie dochód.** Dochód do opodatkowania zależy od remanentów, składek i odliczeń; liczy go moduł PIT.

## Konsekwencje

- Karty liczą się po kolei przy każdym wejściu na pulpit, więc mogą tylko szybko czytać dane.
- Pominięte pozycje są za odnośnikiem karty: lista ma najwyżej 5 wierszy, a zdanie nad nią podaje liczbę i sumę wszystkich.
