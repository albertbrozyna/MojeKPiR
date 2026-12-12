# ADR-063: Biuro rachunkowe — operatorzy nad wieloma firmami klientów (rozszerzenie ADR-015/016/020)

- **Status:** Zaproponowany (wymaga przeglądu bezpieczeństwa przez człowieka przed merge)
- **Data:** 2026-12-12
- **Etap:** 38
- **Decydujący:** właściciel projektu (scenariusz), implementacja: sesja agenta

## Kontekst

Małe biuro rachunkowe (1–3 osoby) prowadzi wiele jednoosobowych firm. Dotychczas dostęp do firmy = członkostwo użytkownika w tenancie (ADR-015/016). Biuro musiałoby być członkiem każdej firmy klienta osobno (rozproszone role, brak zbiorczego widoku, brak zgody klienta jako obiektu, brak jednego miejsca odwołania dostępu).

## Decyzja

1. **`Biuro` jest agregatem NAD tenantami**, nie tenantem danych biznesowych. Tabele: `biura`, `biuro_czlonkowie` (wlasciciel/operator/asystent, status, grupy), `biuro_grupy`, `biuro_zaproszenia` (operatorzy, token jednorazowy, hash), `biuro_powiazania` (powiązanie biuro↔firma), `biuro_dostepy` (macierz: grupa/osoba → rola firmy). Biuro nie ma `tenant_id` i nie jest filtrowane EF-owym filtrem tenanta; izolacja biur to RLS po członkostwie.
2. **Powiązanie wymaga zgody OBU stron.** Ścieżki: (a) firma zaprasza biuro (Owner firmy, step-up) → operator biura akceptuje; (b) biuro prosi o dostęp (operator z uprawnieniem, step-up) → Owner firmy zatwierdza i ustala **sufit ról** (które role firmy biuro może w ogóle nadać). Aktywne = zgoda klienta + zgoda biura + brak odwołania. Odwołać może każda strona w każdej chwili (natychmiast); odwołanego nie da się wskrzesić (nowe powiązanie = nowa zgoda).
3. **Dostęp POCHODNY, rozstrzygany przy każdym żądaniu, bez cache i bez materializowanych członkostw.** Gdy token ma `tid` firmy, w której użytkownik NIE jest członkiem, `CurrentPermissions` pyta `IDerivedAccessSource`: operator aktywny × powiązanie aktywne × wpis macierzy (osoba lub grupa operatora) ∩ sufit klienta. Wynik to zwykłe uprawnienia istniejących ról firmy (RBAC firmy pozostaje jedynym źródłem prawdy), zawsze `Privileged=true` (wymusza MFA), bez uprawnień `TylkoWlasciciel` i bez roli Owner. Klucze API nigdy nie dostają dostępu pochodnego.
   - *Dlaczego nie materializacja (wiersze członkostwa w firmie klienta):* każda zmiana grupy/odwołanie wymagałaby synchronizacji wielu tabel w wielu tenantach; okno niespójności = dziura bezpieczeństwa. Wyliczenie przy żądaniu daje natychmiastowe odwołanie także dla żywych tokenów (test: „reuse tokenu po odwołaniu = 403/404”). Koszt: kilka zapytań po indeksach na żądanie; akceptowalny dla skali 1–3 operatorów, do rewizji przy dużych biurach.
4. **RLS dalej kluczuje po tenancie, do którego żądanie jest zawężone** (`app.current_tenant`). Operator może zawęzić token (switch-tenant) wyłącznie do firmy z aktywnym powiązaniem i rolą z macierzy. Tabele biura mają osobne polityki po `app.current_biura` (lista biur, w których użytkownik jest AKTYWNYM członkiem, liczona przez serwer z własnych wierszy `biuro_czlonkowie` zaraz po otwarciu połączenia — `BiuroConnectionInterceptor`). Funkcje `app_user()`, `app_tenant()`, `app_biura()`. Tabele `biuro_powiazania`/`biuro_dostepy` mają `tenant_id` i widzą je dwie strony (tenant ALBO biuro) — wyjątek od reguły „jeden klucz” opisany i przetestowany.
   - **Trigger `biuro_powiazania_guard`** egzekwuje zgody w bazie: zgodę klienta i sufit ról ustawia tylko kontekst firmy (i nie operator tego biura), zgodę biura tylko operator poza kontekstem firmy; Aktywne wymaga obu zgód; tożsamość niezmienna; Odwołane nieodwracalne.
   - Bootstrap twórcy biura: transakcyjna zmienna `app.biuro_nowe` (set_config local) ustawiana przez serwer przed INSERT; tylko ona pozwala twórcy zapisać `biura` i pierwszy wiersz członka przed pojawieniem się na liście członków. (Wariant z `xmin = txid_current()` odrzucony: EF wykonuje INSERT w SAVEPOINT, więc xmin = id podtransakcji.)
   - Akceptacja zaproszenia: zmienna `app.biuro_zaproszenie_hash` (hash tokenu) ustawiana przez serwer; tylko ona odsłania wiersz zaproszenia i pozwala na INSERT członka. Brak FK z tabel powiązań do `biura` (brak wyroczni istnienia obcego biura).
5. **Trasy biura nie mają kontekstu tenanta:** middleware zeruje `tid` dla `/api/v1/biuro*`, `/api/v1/me/zaproszenia-biura`, `/bff/biuro`. Operator „w kontekście klienta” nie zarządza biurem i odwrotnie; zasoby i audyt biura nigdy nie trafiają do łańcucha firmy klienta.
6. **Klient zewnętrzny:** rola szablonowa `Klient` (tylko odczyt: dokumenty/raporty/kontrahenci) tworzona w firmie z szablonu, zaproszenie istniejącym przepływem zaproszeń firmy.
7. **Audyt:** `AuditActorType.OfficeOperator`; wpis ma `actorId` = operator i `biuro_id`; hash łańcucha obejmuje `biuro_id` tylko gdy ustawiony (stare łańcuchy weryfikują się bez zmian). Odczyty operatora w firmie klienta są audytowane (`OfficeReadAuditBehavior`), a dashboard zapisuje jeden zbiorczy wpis na klienta. Owner firmy widzi log „Dostęp biura” (`dostep-biura/dziennik`).
8. **MFA i step-up:** operator biura musi mieć MFA (jak rola Accountant; `Security:RequireMfaForPrivilegedRoles`), tworzenie/odwoływanie powiązań wymaga step-up. Limit: 5 biur na konto.
9. **Dashboard agregujący** iteruje po klientach z aktywnym powiązaniem, dla każdego w osobnym zakresie DI z poprawnym kontekstem (bez joinów między tenantami), korzystając z istniejących modułów (kalendarz, import wyciągów, powiadomienia).

## Ryzyka rezydualne (do przeglądu człowieka)

- Zmiany ról wewnątrz biura (np. wyniesienie siebie do właściciela, ochrona ostatniego właściciela) chronione są w warstwie aplikacji — RLS nie porównuje starej i nowej wartości; migracja do triggera możliwa później.
- Właściciel firmy będący jednocześnie operatorem tego samego biura nie może podpisać zgody klienta dla tego powiązania (guard konfliktu interesów) — wymaga drugiego właściciela/innego konta.
- Operator w wielu biurach: do audytu używane jest pierwsze biuro z listy `app.current_biura` (przy dostępie pochodnym biuro wynika z powiązania — do doprecyzowania).
- Dodatkowe zapytanie przy otwarciu każdego połączenia (`app.current_biura`).
- Odczyty w firmie klienta są audytowane przez zachowanie potoku; nowe typy żądań muszą być oznaczone jako zapytania (konwencja).

## Konsekwencje

Nowe uprawnienia `biuro.*` itp. (docs/PERMISSIONS.md), nowe uprawnienia firmy `dostep-biura.odczyt/zarzadzaj`, `klienci-firmy.zapros` (tylko właściciel). Endpointy `/api/v1/biuro/*` poza MCP (sesja człowieka z MFA/step-up; `McpExclusions`). Opis operacyjny: docs/BIURO.md.
