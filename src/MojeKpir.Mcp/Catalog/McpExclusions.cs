namespace MojeKpir.Mcp.Catalog;

/// <summary>Wykluczenie z katalogu narzędzi (z uzasadnieniem — pokrywane testem i dokumentowane w <c>docs/MCP-AGENT-GUIDE.md</c>).</summary>
/// <param name="Method"><c>*</c> albo metoda HTTP.</param>
/// <param name="PathPattern">Ścieżka względem <c>/api/v1</c> (dla BFF pełna): dokładna albo z końcówką <c>/**</c> (cały poddrzewo).</param>
/// <param name="Reason">Dlaczego operacja nie jest narzędziem.</param>
public sealed record McpExclusion(string Method, string PathPattern, string Reason)
{
    public bool Matches(OpenApiOperation operation) =>
        (Method == "*" || string.Equals(Method, operation.Method, StringComparison.Ordinal))
        && (PathPattern.EndsWith("/**", StringComparison.Ordinal)
            ? operation.Path.StartsWith(PathPattern[..^2], StringComparison.Ordinal)
            : operation.Path.Equals(PathPattern, StringComparison.Ordinal));
}

/// <summary>Operacje celowo poza MCP: cykl życia poświadczeń, bezpieczeństwo konta, sekrety. Agent uwierzytelnia się kluczem API lub tokenem.</summary>
public static class McpExclusions
{
    private const string Credentials = "Cykl życia poświadczeń/sesji człowieka — agent używa klucza API lub tokenu dostarczonego przez użytkownika, nie loguje się sam.";
    private const string Account = "Bezpieczeństwo konta osobistego (hasło, e-mail, sesje, MFA) — tylko człowiek w aplikacji.";
    private const string Office = "Biuro rachunkowe (ADR-063): zarządzanie biurem, zgodami i dostępem do firm klientów wymaga sesji człowieka z MFA i step-upu; klucz API nigdy nie dostaje dostępu pochodnego.";
    private const string Secret = "Operacja generuje lub zwraca sekret jednorazowy albo wymaga step-upu; sekrety nigdy nie przechodzą przez MCP.";

    private const string Rejestry = "Pyta zewnętrzny rejestr (wykaz podatników VAT, VIES) i zużywa dzienny limit wspólny dla instancji — sprawdzenie zleca człowiek; agent czyta zapisane wyniki (ADR-095).";

    public static IReadOnlyList<McpExclusion> All { get; } =
    [
        new("*", "/bff/**", "Kanał cookie dla SPA (BFF) — MCP używa publicznego API z kluczem/tokenem."),
        new("*", "/agent/**", "Agent AI wbudowany w aplikację (ADR-058) nie może sterować samym sobą ani zatwierdzać własnych planów — zatwierdza wyłącznie człowiek w aplikacji."),
        new("*", "/auth/**", Credentials),
        new("*", "/account/**", Account),
        new("POST", "/klucze-api", Secret + " Klucze API tworzy człowiek (step-up)."),
        new("DELETE", "/klucze-api/{id}", "Odwołanie klucza wymaga step-upu — tylko człowiek."),
        new("*", "/admin/klucze/**", "Rotacja kluczy szyfrowania (step-up, operacja operatora instancji)."),
        new("*", "/me/zaproszenia/**", "Token zaproszenia pochodzi z e-maila adresata — akceptuje człowiek."),
        new("*", "/biuro/**", Office),
        new("GET", "/biuro", Office),
        new("POST", "/biuro", Office),
        new("*", "/dostep-biura/**", Office),
        new("POST", "/klienci-firmy/zaproszenia", Office),
        new("*", "/me/zaproszenia-biura/**", "Token zaproszenia do biura pochodzi z e-maila adresata i wymaga MFA — akceptuje człowiek."),
        new("*", "/uklady/**", "Układy interfejsu to osobiste i firmowe preferencje prezentacji w SPA (edytor układu) — agent nie ma ekranu ani konta osobistego; stosowany układ jest widoczny w odpowiedziach metadane-formularza/listy."),
        new("*", "/uklady", "Układy interfejsu to osobiste i firmowe preferencje prezentacji w SPA (edytor układu) — agent nie ma ekranu ani konta osobistego; stosowany układ jest widoczny w odpowiedziach metadane-formularza/listy."),
        new("*", "/me/pulpit", "Ekran startowy SPA; te same dane dają narzędzia kalendarza, rozrachunków, księgi i ewidencji."),
        new("*", "/wyglad/**", "Kolory i tryb jasny/ciemny ekranów SPA — agent nie ma ekranu."),
        new("*", "/wyglad", "Kolory i tryb jasny/ciemny ekranów SPA — agent nie ma ekranu."),
        new("POST", "/raporty/definicje", "Układanie własnych raportów wymaga zalogowanej osoby (raporty osobiste i firmowe, edytor z podglądem) — klucz API tylko je czyta i uruchamia (ADR-102)."),
        new("POST", "/raporty/definicje/**", "Układanie własnych raportów wymaga zalogowanej osoby (raporty osobiste i firmowe, edytor z podglądem) — klucz API tylko je czyta i uruchamia (ADR-102)."),
        new("PUT", "/raporty/definicje/{id}", "Układanie własnych raportów wymaga zalogowanej osoby (raporty osobiste i firmowe, edytor z podglądem) — klucz API tylko je czyta i uruchamia (ADR-102)."),
        new("DELETE", "/raporty/definicje/{id}", "Układanie własnych raportów wymaga zalogowanej osoby (raporty osobiste i firmowe, edytor z podglądem) — klucz API tylko je czyta i uruchamia (ADR-102)."),
        new("*", "/dodatki/**", "Rejestr ekranów dodatków i ich metadane służą generowaniu ekranów SPA, a lista dodatków — administratorowi instancji; agent korzysta z endpointów samych dodatków (ADR-069)."),
        new("*", "/dodatki", "Rejestr ekranów dodatków i ich metadane służą generowaniu ekranów SPA, a lista dodatków — administratorowi instancji; agent korzysta z endpointów samych dodatków (ADR-069)."),
        new("POST", "/akcje/wlasne/{id}/rotacja-sekretu", Secret),
        new("POST", "/kopie-zapasowe/przywroc", "Przywracanie kopii (plik archiwum + hasło, step-up) — tylko człowiek; nie przez agenta."),
        new("POST", "/raport-zgodnosci/weryfikacja", "Weryfikacja przesłanej kopii pakietu (plik ZIP w multipart) — wykonuje człowiek; zapisany pakiet agent sprawdza przez get_raport_zgodnosci_by_id_weryfikacja."),
        new("POST", "/webhooki", Secret + " Webhook tworzy człowiek (odpowiedź zawiera sekret podpisu)."),
        new("POST", "/webhooki/{id}/rotacja-sekretu", Secret),
        new("POST", "/kontrahenci/{id}/weryfikacje/biala-lista", Rejestry),
        new("POST", "/kontrahenci/{id}/weryfikacje/vies", Rejestry),
        new("POST", "/kontrahenci/{id}/rachunki/{rachunekId}/weryfikuj", Rejestry),
        new("GET", "/weryfikacje/podmiot", Rejestry),
        new("POST", "/ocr/zadania/{id}/akceptuj", "Akceptacja odczytanego szkicu dokumentu (może utworzyć lub zmienić kontrahenta) — decyzja człowieka po weryfikacji pól; agent może zlecić odczyt i obejrzeć szkic."),
        new("POST", "/ocr/zadania/{id}/odrzuc", "Odrzucenie szkicu odczytu dokumentu — decyzja człowieka w aplikacji."),
        new("POST", "/wymiana/import/rozpoznaj", "Upload pliku wymiany danych (multipart) — plik dostarcza człowiek w kreatorze importu; agent przegląda historię i profile."),
        new("POST", "/wymiana/import/podglad", "Upload pliku wymiany danych (multipart) — plik dostarcza człowiek w kreatorze importu; agent przegląda historię i profile."),
        new("POST", "/wymiana/import", "Upload i zatwierdzenie importu (multipart) — masowy zapis wykonuje człowiek po obejrzeniu raportu próbnego przebiegu."),
        new("POST", "/wymiana/eksport", "Eksport zwraca plik binarny z pełnymi danymi (dane osobowe) — pobiera człowiek w aplikacji."),
        new("POST", "/wymiana/eksport/zadania", "Zlecenie eksportu, którego plik pobiera wyłącznie człowiek w aplikacji (dane osobowe) — agent widzi tylko stan zadań."),
        new("GET", "/wymiana/eksport/zadania/{id}/plik", "Pobranie pliku eksportu (binarne, dane osobowe) — tylko człowiek w aplikacji."),
        new("DELETE", "/wymiana/eksport/zadania/{id}", "Usunięcie wyniku eksportu — czynność człowieka, który pobiera plik."),
        new("GET", "/faktury/{id}/pdf", "Wydruk faktury to plik binarny (PDF) — dane faktury agent czyta z get_faktury_by_id, plik pobiera człowiek albo integracja kluczem API."),
        new("GET", "/faktury/{id}/ksef/xml", "Plik XML faktury pobiera człowiek albo integracja kluczem API — agent sprawdza gotowość przez get_faktury_by_id_ksef."),
        new("GET", "/ksef/polaczenie", "Stan połączenia firmy z KSeF (dane certyfikatu) ogląda człowiek w aplikacji."),
        new("PUT", "/ksef/polaczenie", "Token i certyfikat KSeF podaje wyłącznie właściciel firmy w aplikacji."),
        new("DELETE", "/ksef/polaczenie", "Usunięcie poświadczeń KSeF — decyzja właściciela firmy."),
        new("POST", "/ksef/polaczenie/test", "Uwierzytelnienie w KSeF w imieniu firmy zleca właściciel w aplikacji."),
        new("POST", "/faktury/{id}/ksef/wyslij", "Przekazanie faktury do systemu państwowego jest nieodwracalne — zleca je człowiek; agent widzi stan przez get_ksef_wysylki."),
        new("POST", "/ksef/wyslij-oczekujace", "Zbiorcze przekazanie faktur do systemu państwowego jest nieodwracalne — zleca je człowiek."),
        new("POST", "/ksef/wysylki/{id}/ponow", "Ponowienie wysyłki do systemu państwowego zleca człowiek po obejrzeniu przyczyny."),
        new("GET", "/ksef/wysylki/{id}/xml", "Archiwalny plik XML pobiera człowiek albo integracja kluczem API."),
        new("GET", "/ksef/wysylki/{id}/upo", "Urzędowe poświadczenie odbioru (plik) pobiera człowiek albo integracja kluczem API."),
        new("POST", "/faktury/{id}/ksef/wystaw-offline", "Wystawienie faktury offline zleca jej przesłanie do systemu państwowego i podpisuje ją certyfikatem firmy — decyzja człowieka; agent widzi stan przez get_ksef_offline."),
        new("GET", "/faktury/{id}/ksef/offline", "Wybór trybu offline i jego terminów ogląda człowiek przed wystawieniem faktury."),
        new("POST", "/ksef/offline/{id}/korekta-techniczna", "Korektę techniczną w systemie państwowym zleca człowiek po obejrzeniu przyczyny odrzucenia."),
        new("POST", "/ksef/offline/{id}/doslij-ponownie", "Ponowne przesłanie do systemu państwowego zleca człowiek po nadaniu uprawnień."),
        new("GET", "/ksef/offline/stan", "Dane certyfikatu offline ogląda człowiek w aplikacji."),
        new("PUT", "/ksef/offline/certyfikat", "Certyfikat i klucz prywatny podaje wyłącznie właściciel firmy w aplikacji."),
        new("DELETE", "/ksef/offline/certyfikat", "Usunięcie certyfikatu — decyzja właściciela firmy."),
        new("GET", "/ksef/offline/komunikaty", "Komunikaty o awariach (podstawę trybu awaryjnego) prowadzi człowiek w aplikacji."),
        new("GET", "/ksef/offline/komunikaty/{id}", "Komunikaty o awariach (podstawę trybu awaryjnego) prowadzi człowiek w aplikacji."),
        new("POST", "/ksef/offline/komunikaty", "Tryb awaryjny zmienia podstawę prawną i terminy faktur — włącza go właściciel firmy po potwierdzeniu tożsamości."),
        new("POST", "/ksef/offline/komunikaty/{id}/zakoncz", "Koniec awarii wyznacza terminy przesłania faktur — zapisuje go właściciel firmy."),
        new("POST", "/ksef/offline/komunikaty/{id}/uniewaznij", "Unieważnienie komunikatu o awarii — decyzja właściciela firmy."),
        new("PUT", "/ksef/zakupy/import", "Automatyczne pobieranie z systemu państwowego w imieniu firmy włącza człowiek; agent widzi stan przez get_ksef_zakupy_import."),
        new("POST", "/ksef/zakupy/import/uruchom", "Żądanie do systemu państwowego w imieniu firmy zleca człowiek; wykryte faktury agent czyta przez get_ksef_zakupy."),
        new("POST", "/ksef/zakupy/{id}/pobierz-plik", "Ponowne pobranie pliku z systemu państwowego zleca człowiek po obejrzeniu przyczyny."),
        new("GET", "/ksef/zakupy/{id}/xml", "Plik XML faktury pobiera człowiek albo integracja kluczem API; dane agent czyta przez get_ksef_zakupy_by_id."),
        new("PUT", "/ksef/sprzedaz/import", "Pobieranie listy sprzedaży z systemu państwowego w imieniu firmy włącza człowiek; agent widzi stan przez get_ksef_sprzedaz_import."),
        new("POST", "/ksef/sprzedaz/import/uruchom", "Żądanie do systemu państwowego w imieniu firmy zleca człowiek; wynik agent czyta przez get_ksef_uzgodnienie."),
        new("POST", "/ksef/zakupy/{id}/powiaz", "Czy faktura z KSeF i dokument to ta sama faktura, rozstrzyga człowiek; propozycje agent czyta przez get_ksef_uzgodnienie."),
        new("POST", "/ksef/uzgodnienie/{id}/wyjasnij", "Uznanie różnicy za wyjaśnioną to decyzja człowieka; agent czyta różnice przez get_ksef_uzgodnienie."),
        new("POST", "/ksef/uzgodnienie/{id}/cofnij", "Cofnięcie wyjaśnienia różnicy to decyzja człowieka."),
        new("GET", "/faktury/{id}/wizualizacja-ksef", "Wizualizacja to plik PDF; numer KSeF i stan agent czyta z get_ksef_wysylki_by_id."),
        new("POST", "/zakupy/ksef/odczyt", "Upload pliku XML faktury (multipart) — plik dostarcza człowiek w aplikacji; agent pracuje na zapisanym szkicu zakupu."),
        new("POST", "/faktury/{id}/wyslij-email", "Wysłanie wiadomości na zewnątrz w imieniu firmy — decyzja człowieka; agent widzi propozycję treści i historię wysyłek."),
        new("POST", "/windykacja/pisma/{id}/wyslij-email", "Wysłanie wiadomości na zewnątrz w imieniu firmy — decyzja człowieka; agent widzi propozycję treści i historię wysyłek."),
        new("POST", "/firma/wydruki/podglad", "Podgląd wydruku to plik binarny (PDF) do obejrzenia przez człowieka."),
        new("POST", "/wyciagi/podglad", "Upload pliku wyciągu (multipart) — plik bankowy dostarcza człowiek w aplikacji; agent przegląda zaimportowane dane."),
        new("POST", "/wyciagi", "Upload i zatwierdzenie pliku wyciągu (multipart) — import wykonuje człowiek w aplikacji po obejrzeniu podglądu."),
        new("POST", "/paczki-przelewow/{id}/weryfikuj", "Sprawdzenie pyta zewnętrzny wykaz podatników VAT i otwiera drogę do utworzenia pliku — zleca je człowiek; agent widzi wyniki."),
        new("POST", "/paczki-przelewow/{id}/pozycje/{pozycjaId}/akceptuj-ryzyko", "Akceptacja ryzyka przelewu to osobista decyzja właściciela."),
        new("POST", "/paczki-przelewow/{id}/generuj", "Plik przelewów prowadzi do wypływu pieniędzy — tworzy go człowiek."),
        new("GET", "/paczki-przelewow/{id}/plik", "Plik do banku zawiera pełne numery rachunków — pobiera go człowiek."),
        new("POST", "/paczki-przelewow/{id}/zrealizowana", "To, że bank wykonał przelewy, stwierdza człowiek; oznaczenie rozlicza zobowiązania."),
        new("POST", "/paczki-przelewow/{id}/anuluj", "Anulowanie zwalnia zobowiązania do kolejnej paczki; człowiek musi wiedzieć, czy pliku nie wgrano do banku."),
        new("PUT", "/paczki-przelewow/ustawienia", "Ustawienia mogą osłabić ochronę przed podmianą rachunku — zmienia je właściciel po ponownym potwierdzeniu tożsamości."),
        new("POST", "/faktury-cykliczne/{id}/uruchom", "Harmonogram sam tworzy dokumenty firmy — uruchamia go człowiek po sprawdzeniu podglądu."),
        new("POST", "/faktury-cykliczne/{id}/wstrzymaj", "Wstrzymanie oznacza brak faktur dla klienta — decyduje człowiek."),
        new("POST", "/faktury-cykliczne/{id}/wznow", "Przy wznowieniu człowiek decyduje, co zrobić z zaległymi terminami."),
        new("POST", "/faktury-cykliczne/{id}/przygotuj", "Szkic poza terminem zużywa termin harmonogramu — zleca go człowiek."),
        new("POST", "/faktury-cykliczne/{id}/terminy/{termin}/pomin", "Pominięcie terminu to rezygnacja z faktury — decyduje człowiek."),
        new("DELETE", "/faktury-cykliczne/{id}/terminy/{termin}/pomin", "Cofnięcie pominięcia przywraca fakturę do wystawienia — decyduje człowiek."),
        new("POST", "/faktury-cykliczne/{id}/automat", "Zgoda na wystawianie i wysyłanie faktur bez sprawdzania należy do właściciela i wymaga potwierdzenia tożsamości."),
        new("DELETE", "/faktury-cykliczne/{id}/automat", "Zgodę na automat zmienia człowiek."),
        new("DELETE", "/faktury-cykliczne/{id}", "Harmonogram usuwa człowiek."),
        new("POST", "/zalaczniki", "Obsługiwane przez dedykowane narzędzie attachment_upload (multipart)."),
        new("POST", "/zalaczniki/{id}/wersje", "Obsługiwane przez dedykowane narzędzie attachment_upload (multipart)."),
        new("GET", "/zalaczniki/{id}/tresc", "Obsługiwane przez dedykowane narzędzie attachment_download (binarne)."),
    ];

    public static McpExclusion? Find(OpenApiOperation operation) => All.FirstOrDefault(exclusion => exclusion.Matches(operation));
}
