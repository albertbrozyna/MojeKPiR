using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Infrastructure.Ksef;

/// <summary>Token dostępu w pamięci procesu. Klasa bez <c>ToString</c> — treść nie trafi do logu.</summary>
internal sealed class TokenDostepuKsef(string dostep, DateTimeOffset waznyDo, string odswiezania, DateTimeOffset odswiezanieDo)
{
    public string Dostep { get; } = dostep;

    public DateTimeOffset WaznyDo { get; } = waznyDo;

    public string Odswiezania { get; } = odswiezania;

    public DateTimeOffset OdswiezanieDo { get; } = odswiezanieDo;
}

/// <summary>Tokeny dostępu wg połączenia i jego poświadczenia: zmiana poświadczenia unieważnia wpis. Nigdy nie trafiają do bazy.</summary>
internal sealed class TokenyKsef
{
    public ConcurrentDictionary<(Guid Polaczenie, string Poswiadczenie), TokenDostepuKsef> Wpisy { get; } = new();

    public static (Guid, string) Klucz(PolaczenieKsef p) => (p.Id.Value, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p.PoswiadczenieZaszyfrowane))));
}

/// <summary>Klucze publiczne KSeF (dane publiczne) wg środowiska.</summary>
internal sealed class KluczeKsef
{
    public ConcurrentDictionary<SrodowiskoKsef, (IReadOnlyList<KluczPublicznyKsef> Klucze, DateTimeOffset Pobrano)> Wpisy { get; } = new();
}

internal sealed record KluczPublicznyKsef(byte[] Certificate, string PublicKeyId, DateTimeOffset ValidFrom, DateTimeOffset ValidTo, IReadOnlyList<string> Usage);

/// <summary>Klucz AES sesji; zerowany przy zwolnieniu.</summary>
internal sealed class SesjaRoboczaKsef(string referencja, DateTimeOffset waznaDo, byte[] klucz, byte[] iv) : ISesjaRoboczaKsef
{
    public string Referencja { get; } = referencja;

    public DateTimeOffset WaznaDo { get; } = waznaDo;

    public byte[] Szyfruj(byte[] tresc)
    {
        using var aes = Aes.Create();
        aes.Key = klucz;
        return aes.EncryptCbc(tresc, iv, PaddingMode.PKCS7);
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(klucz);
}

/// <summary>
/// Klient API KSeF 2.0 (OpenAPI v2, 2026-12-24, V-06; ADR-094). Nie ponawia przesłania faktury: przy braku odpowiedzi zwraca wynik niepewny, który rozstrzyga procesor.
/// Jedyne powtórzenie dotyczy 401 — żądanie z odrzuconym tokenem na pewno się nie wykonało.
/// </summary>
internal sealed partial class KsefHttpGateway(
    IHttpClientFactory klienci, IFieldEncryptor encryptor, TokenyKsef tokeny, KluczeKsef klucze, IOptions<KsefOptions> options, TimeProvider time) : IKsefGateway
{
    public const string Klient = "ksef";

    private const string SzyfrowanieTokena = "KsefTokenEncryption";
    private const string SzyfrowanieKlucza = "SymmetricKeyEncryption";

    /// <summary>„Nieznany identyfikator klucza publicznego” — KSeF wymienił certyfikat od ostatniego pobrania listy.</summary>
    private const int NieznanyKlucz = 21470;

    private const int MaksStron = 20;
    private const int MaksOdpytan = 20;

    private static readonly TimeSpan WaznoscKluczy = TimeSpan.FromHours(1);
    private static readonly TimeSpan Zapas = TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<WynikKsef<bool>> SprawdzAsync(PolaczenieKsef polaczenie, CancellationToken cancellationToken)
    {
        tokeny.Wpisy.TryRemove(TokenyKsef.Klucz(polaczenie), out _);
        var wynik = await TokenAsync(polaczenie, cancellationToken).ConfigureAwait(false);
        return wynik.Blad is { } blad ? blad : true;
    }

    public async Task<WynikKsef<ISesjaRoboczaKsef>> OtworzSesjeAsync(PolaczenieKsef polaczenie, FormularzKsef formularz, CancellationToken cancellationToken)
    {
        var klucz = RandomNumberGenerator.GetBytes(32);
        var iv = RandomNumberGenerator.GetBytes(16);
        var wynik = await ZKluczemAsync(polaczenie.Srodowisko, SzyfrowanieKlucza, k => ZTokenemAsync<OdpSesja>(
            polaczenie,
            () => Zadanie(HttpMethod.Post, "sessions/online", new
            {
                formCode = new { systemCode = formularz.KodSystemowy, schemaVersion = formularz.WersjaSchemy, value = formularz.Kod },
                encryption = new { encryptedSymmetricKey = Oaep(k, klucz), initializationVector = Convert.ToBase64String(iv), publicKeyId = k.PublicKeyId },
            }),
            cancellationToken), cancellationToken).ConfigureAwait(false);
        return wynik.Wartosc is { ReferenceNumber: { } referencja } s
            ? new WynikKsef<ISesjaRoboczaKsef>(new SesjaRoboczaKsef(referencja, s.ValidUntil, klucz, iv), null)
            : wynik.Blad ?? Nieczytelna();
    }

    public async Task<WynikKsef<string>> WyslijFaktureAsync(PolaczenieKsef polaczenie, ISesjaRoboczaKsef sesja, PlikDoWyslaniaKsef plik, CancellationToken cancellationToken)
    {
        var szyfrogram = ((SesjaRoboczaKsef)sesja).Szyfruj(plik.Tresc);
        var wynik = await ZTokenemAsync<OdpReferencja>(
            polaczenie,
            () => Zadanie(HttpMethod.Post, $"sessions/online/{Sciezka(sesja.Referencja)}/invoices", new
            {
                invoiceHash = Skrot(plik.Tresc), invoiceSize = plik.Tresc.Length, encryptedInvoiceHash = Skrot(szyfrogram), encryptedInvoiceSize = szyfrogram.Length,
                encryptedInvoiceContent = Convert.ToBase64String(szyfrogram), offlineMode = plik.Offline, hashOfCorrectedInvoice = plik.SkrotKorygowanej,
            }),
            cancellationToken).ConfigureAwait(false);
        return wynik.Wartosc?.ReferenceNumber is { } referencja ? referencja : wynik.Blad ?? Nieczytelna();
    }

    public async Task<WynikKsef<bool>> ZamknijSesjeAsync(PolaczenieKsef polaczenie, string sesja, CancellationToken cancellationToken)
    {
        var wynik = await ZTokenemAsync(polaczenie, () => Zadanie(HttpMethod.Post, $"sessions/online/{Sciezka(sesja)}/close"), (_, _) => Task.FromResult<bool?>(true), cancellationToken)
            .ConfigureAwait(false);
        return wynik.Blad is { } blad ? blad : true;
    }

    public async Task<WynikKsef<StatusKsef>> StatusSesjiAsync(PolaczenieKsef polaczenie, string sesja, CancellationToken cancellationToken)
    {
        var wynik = await ZTokenemAsync<OdpStatus>(polaczenie, () => Zadanie(HttpMethod.Get, $"sessions/{Sciezka(sesja)}"), cancellationToken).ConfigureAwait(false);
        return wynik.Wartosc?.Status is { } s ? s.Opis() : wynik.Blad ?? Nieczytelna();
    }

    public async Task<WynikKsef<IReadOnlyList<FakturaWSesjiKsef>>> FakturySesjiAsync(PolaczenieKsef polaczenie, string sesja, CancellationToken cancellationToken)
    {
        List<FakturaWSesjiKsef> faktury = [];
        string? kontynuacja = null;
        for (var strona = 0; strona < MaksStron; strona++)
        {
            var wynik = await ZTokenemAsync<OdpFaktury>(
                polaczenie,
                () =>
                {
                    var z = Zadanie(HttpMethod.Get, $"sessions/{Sciezka(sesja)}/invoices?pageSize=1000");
                    if (kontynuacja is not null)
                    {
                        z.Headers.Add("x-continuation-token", kontynuacja);
                    }

                    return z;
                },
                cancellationToken).ConfigureAwait(false);
            if (wynik.Wartosc is not { Invoices: { } lista } odp)
            {
                return wynik.Blad ?? Nieczytelna();
            }

            faktury.AddRange(lista.Select(Faktura));
            kontynuacja = odp.ContinuationToken;
            if (string.IsNullOrEmpty(kontynuacja))
            {
                return faktury;
            }
        }

        // Niepełna lista nie może udawać pełnej: brak faktury oznaczałby zgodę na ponowne przesłanie.
        return new BladKsef(RodzajBleduKsef.Niepewny, null, "Lista faktur sesji KSeF jest zbyt długa.");
    }

    public async Task<WynikKsef<FakturaWSesjiKsef>> StatusFakturyAsync(PolaczenieKsef polaczenie, string sesja, string faktura, CancellationToken cancellationToken)
    {
        var wynik = await ZTokenemAsync<OdpFaktura>(polaczenie, () => Zadanie(HttpMethod.Get, $"sessions/{Sciezka(sesja)}/invoices/{Sciezka(faktura)}"), cancellationToken).ConfigureAwait(false);
        return wynik.Wartosc is { Status: not null } f ? Faktura(f) : wynik.Blad ?? Nieczytelna();
    }

    public async Task<WynikKsef<byte[]>> PobierzUpoAsync(PolaczenieKsef polaczenie, string sesja, string faktura, CancellationToken cancellationToken) =>
        await ZTokenemAsync(
            polaczenie, () => Zadanie(HttpMethod.Get, $"sessions/{Sciezka(sesja)}/invoices/{Sciezka(faktura)}/upo"), (r, ct) => r.Content.ReadAsByteArrayAsync(ct)!, cancellationToken)
            .ConfigureAwait(false);

    // ---------- Uwierzytelnienie ----------

    private async Task<WynikKsef<string>> TokenAsync(PolaczenieKsef p, CancellationToken ct)
    {
        var wpis = TokenyKsef.Klucz(p);
        var teraz = time.GetUtcNow();
        if (tokeny.Wpisy.TryGetValue(wpis, out var token))
        {
            if (token.WaznyDo - Zapas > teraz)
            {
                return token.Dostep;
            }

            if (token.OdswiezanieDo - Zapas > teraz)
            {
                var odswiezony = await WyslijAsync<OdpTokeny>(p.Srodowisko, ZTokenem(Zadanie(HttpMethod.Post, "auth/token/refresh"), token.Odswiezania), ct).ConfigureAwait(false);
                if (odswiezony.Wartosc?.AccessToken is { } a)
                {
                    tokeny.Wpisy[wpis] = new TokenDostepuKsef(a.Token, a.ValidUntil, token.Odswiezania, token.OdswiezanieDo);
                    return a.Token;
                }
            }

            tokeny.Wpisy.TryRemove(wpis, out _);
        }

        var nowy = await UwierzytelnijAsync(p, ct).ConfigureAwait(false);
        if (nowy.Wartosc is not { } t)
        {
            // Odmowa na etapie logowania to problem poświadczenia, nie faktury.
            return nowy.Blad!.Rodzaj == RodzajBleduKsef.Odmowa ? nowy.Blad with { Rodzaj = RodzajBleduKsef.Uwierzytelnienie } : nowy.Blad;
        }

        tokeny.Wpisy[wpis] = t;
        return t.Dostep;
    }

    private async Task<WynikKsef<TokenDostepuKsef>> UwierzytelnijAsync(PolaczenieKsef p, CancellationToken ct)
    {
        var wyzwanie = await WyslijAsync<OdpWyzwanie>(p.Srodowisko, Zadanie(HttpMethod.Post, "auth/challenge"), ct).ConfigureAwait(false);
        if (wyzwanie.Wartosc is not { Challenge: { } kod } w)
        {
            return wyzwanie.Blad ?? Nieczytelna();
        }

        var poswiadczenie = await new SejfKsef(encryptor).OtworzAsync(p, ct).ConfigureAwait(false);
        var start = p.Metoda == MetodaKsef.Token
            ? await ZKluczemAsync(p.Srodowisko, SzyfrowanieTokena, k => WyslijAsync<OdpLogowanie>(
                p.Srodowisko,
                Zadanie(HttpMethod.Post, "auth/ksef-token", new
                {
                    challenge = kod, contextIdentifier = new { type = "Nip", value = p.Nip },
                    encryptedToken = Oaep(k, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{poswiadczenie.Token}|{w.TimestampMs}"))), publicKeyId = k.PublicKeyId,
                }),
                ct), ct).ConfigureAwait(false)
            : await WyslijAsync<OdpLogowanie>(p.Srodowisko, Xml("auth/xades-signature", PodpisXades.ZadanieUwierzytelnienia(kod, p.Nip, poswiadczenie, time.GetUtcNow())), ct).ConfigureAwait(false);
        if (start.Wartosc is not { ReferenceNumber: { } referencja, AuthenticationToken.Token: { } tymczasowy })
        {
            return start.Blad ?? Nieczytelna();
        }

        for (var i = 0; i < MaksOdpytan; i++)
        {
            var stan = await WyslijAsync<OdpStatus>(p.Srodowisko, ZTokenem(Zadanie(HttpMethod.Get, $"auth/rev2/{Sciezka(referencja)}"), tymczasowy), ct).ConfigureAwait(false);
            if (stan.Wartosc?.Status is not { } s)
            {
                return stan.Blad ?? Nieczytelna();
            }

            if (s.Code == 200)
            {
                var odp = await WyslijAsync<OdpTokeny>(p.Srodowisko, ZTokenem(Zadanie(HttpMethod.Post, "auth/token/redeem"), tymczasowy), ct).ConfigureAwait(false);
                return odp.Wartosc is { AccessToken: { } a, RefreshToken: { } r } ? new TokenDostepuKsef(a.Token, a.ValidUntil, r.Token, r.ValidUntil) : odp.Blad ?? Nieczytelna();
            }

            if (s.Code != 100)
            {
                return new BladKsef(s.Code >= 500 ? RodzajBleduKsef.Niepewny : RodzajBleduKsef.Uwierzytelnienie, s.Code, s.Opis().Opis ?? "KSeF odrzucił uwierzytelnienie.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250 * (i + 1)), time, ct).ConfigureAwait(false);
        }

        return new BladKsef(RodzajBleduKsef.Niepewny, 100, "KSeF nie zakończył uwierzytelniania w oczekiwanym czasie.");
    }

    // ---------- Klucze publiczne ----------

    /// <summary>Wykonuje żądanie z aktualnym kluczem publicznym; po rotacji klucza (21470) pobiera listę od nowa i próbuje jeszcze raz.</summary>
    private async Task<WynikKsef<T>> ZKluczemAsync<T>(SrodowiskoKsef srodowisko, string uzycie, Func<KluczPublicznyKsef, Task<WynikKsef<T>>> zadanie, CancellationToken ct)
    {
        for (var proba = 0; ; proba++)
        {
            var klucz = await KluczAsync(srodowisko, uzycie, ct).ConfigureAwait(false);
            if (klucz.Wartosc is not { } k)
            {
                return klucz.Blad!;
            }

            var wynik = await zadanie(k).ConfigureAwait(false);
            if (proba > 0 || wynik.Blad?.Kod != NieznanyKlucz)
            {
                return wynik;
            }

            klucze.Wpisy.TryRemove(srodowisko, out _);
        }
    }

    private async Task<WynikKsef<KluczPublicznyKsef>> KluczAsync(SrodowiskoKsef srodowisko, string uzycie, CancellationToken ct)
    {
        var teraz = time.GetUtcNow();
        if (!klucze.Wpisy.TryGetValue(srodowisko, out var wpis) || teraz - wpis.Pobrano > WaznoscKluczy)
        {
            var wynik = await WyslijAsync<List<KluczPublicznyKsef>>(srodowisko, Zadanie(HttpMethod.Get, "security/public-key-certificates"), ct).ConfigureAwait(false);
            if (wynik.Wartosc is not { } lista)
            {
                return wynik.Blad!;
            }

            klucze.Wpisy[srodowisko] = wpis = (lista, teraz);
        }

        var klucz = wpis.Klucze.Where(k => k.Usage.Contains(uzycie) && k.ValidFrom <= teraz && k.ValidTo > teraz).MaxBy(k => k.ValidFrom);
        return klucz is null ? new BladKsef(RodzajBleduKsef.Niepewny, null, "KSeF nie udostępnia ważnego klucza publicznego.") : klucz;
    }

    private static string Oaep(KluczPublicznyKsef klucz, byte[] dane)
    {
        using var cert = X509CertificateLoader.LoadCertificate(klucz.Certificate);
        using var rsa = cert.GetRSAPublicKey() ?? throw new CryptographicException("Klucz publiczny KSeF nie jest kluczem RSA.");
        return Convert.ToBase64String(rsa.Encrypt(dane, RSAEncryptionPadding.OaepSHA256));
    }

    // ---------- HTTP ----------

    private static string Sciezka(string referencja) => Uri.EscapeDataString(referencja);

    private static string Skrot(byte[] dane) => Convert.ToBase64String(SHA256.HashData(dane));

    private static BladKsef Nieczytelna() => new(RodzajBleduKsef.Niepewny, null, "KSeF zwrócił nieczytelną odpowiedź.");

    private static HttpRequestMessage Zadanie(HttpMethod metoda, string sciezka, object? tresc = null) =>
        new(metoda, new Uri(sciezka, UriKind.Relative)) { Content = tresc is null ? null : JsonContent.Create(tresc, tresc.GetType(), options: Json) };

    private static HttpRequestMessage Xml(string sciezka, byte[] tresc)
    {
        var z = new HttpRequestMessage(HttpMethod.Post, new Uri(sciezka, UriKind.Relative)) { Content = new ByteArrayContent(tresc) };
        z.Content.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        return z;
    }

    private static HttpRequestMessage ZTokenem(HttpRequestMessage z, string token)
    {
        z.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return z;
    }

    private Task<WynikKsef<T>> ZTokenemAsync<T>(PolaczenieKsef p, Func<HttpRequestMessage> zadanie, CancellationToken ct)
        where T : class =>
        ZTokenemAsync(p, zadanie, (r, c) => r.Content.ReadFromJsonAsync<T>(Json, c), ct);

    private async Task<WynikKsef<T>> ZTokenemAsync<T>(PolaczenieKsef p, Func<HttpRequestMessage> zadanie, Func<HttpResponseMessage, CancellationToken, Task<T?>> odczyt, CancellationToken ct)
    {
        for (var proba = 0; ; proba++)
        {
            var token = await TokenAsync(p, ct).ConfigureAwait(false);
            if (token.Wartosc is not { } t)
            {
                return token.Blad!;
            }

            var wynik = await WyslijAsync(p.Srodowisko, ZTokenem(zadanie(), t), odczyt, ct).ConfigureAwait(false);
            if (proba > 0 || wynik.Blad?.Kod != (int)HttpStatusCode.Unauthorized)
            {
                return wynik;
            }

            tokeny.Wpisy.TryRemove(TokenyKsef.Klucz(p), out _);
        }
    }

    private Task<WynikKsef<T>> WyslijAsync<T>(SrodowiskoKsef srodowisko, HttpRequestMessage zadanie, CancellationToken ct)
        where T : class =>
        WyslijAsync(srodowisko, zadanie, (r, c) => r.Content.ReadFromJsonAsync<T>(Json, c), ct);

    private async Task<WynikKsef<T>> WyslijAsync<T>(SrodowiskoKsef srodowisko, HttpRequestMessage zadanie, Func<HttpResponseMessage, CancellationToken, Task<T?>> odczyt, CancellationToken ct)
    {
        // Ostatnia zapora: bez włączonej funkcji (wysyłka, pobieranie) i dopuszczonego środowiska żadne żądanie nie opuszcza programu.
        var ustawienia = options.Value;
        if (!ZaporaKsef.Dozwolone(ustawienia, zadanie.RequestUri!.OriginalString) || !ustawienia.Dla(srodowisko).Dozwolone)
        {
            throw new InvalidOperationException("Połączenie z tym środowiskiem KSeF jest wyłączone w konfiguracji.");
        }

        using (zadanie)
        {
            try
            {
                var baza = ustawienia.Dla(srodowisko).AdresApi;
                zadanie.RequestUri = new Uri(new Uri(baza.EndsWith('/') ? baza : baza + "/"), zadanie.RequestUri!);
                using var klient = klienci.CreateClient(Klient);
                using var odpowiedz = await klient.SendAsync(zadanie, ct).ConfigureAwait(false);
                if (!odpowiedz.IsSuccessStatusCode)
                {
                    return await BladAsync(odpowiedz, ct).ConfigureAwait(false);
                }

                return await odczyt(odpowiedz, ct).ConfigureAwait(false) is { } wartosc ? wartosc : Nieczytelna();
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                return new BladKsef(RodzajBleduKsef.Niepewny, (int?)(ex as HttpRequestException)?.StatusCode, "Brak odpowiedzi KSeF.");
            }
            catch (JsonException)
            {
                return Nieczytelna();
            }
        }
    }

    private async Task<BladKsef> BladAsync(HttpResponseMessage r, CancellationToken ct)
    {
        var http = (int)r.StatusCode;
        var (kod, opis) = Wyjatek(await r.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
        opis ??= string.Create(CultureInfo.InvariantCulture, $"KSeF odpowiedział stanem HTTP {http}.");
        return http switch
        {
            429 => new BladKsef(RodzajBleduKsef.Limit, http, opis, r.Headers.RetryAfter is { } p ? p.Delta ?? p.Date - time.GetUtcNow() : null),
            401 or 403 => new BladKsef(RodzajBleduKsef.Uwierzytelnienie, http, opis),
            >= 500 or 408 or < 400 => new BladKsef(RodzajBleduKsef.Niepewny, http, opis),
            _ => new BladKsef(RodzajBleduKsef.Odmowa, kod ?? http, opis),
        };
    }

    /// <summary>Kod i opis błędu: <c>problem+json</c> z listą <c>errors</c> albo starszy <c>exception.exceptionDetailList</c>.</summary>
    internal static (int? Kod, string? Opis) Wyjatek(byte[] tresc)
    {
        try
        {
            using var doc = JsonDocument.Parse(tresc);
            var korzen = doc.RootElement;
            if (korzen.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }

            if (Tablica(korzen, "errors") is { } e)
            {
                return Pierwszy(e, "code", "description");
            }

            if (korzen.TryGetProperty("exception", out var wyjatek) && wyjatek.ValueKind == JsonValueKind.Object && Tablica(wyjatek, "exceptionDetailList") is { } x)
            {
                return Pierwszy(x, "exceptionCode", "exceptionDescription");
            }

            return (null, Tekst(korzen, "detail") ?? Tekst(korzen, "title"));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static JsonElement? Tablica(JsonElement e, string nazwa) =>
        e.TryGetProperty(nazwa, out var t) && t.ValueKind == JsonValueKind.Array && t.GetArrayLength() > 0 && t[0].ValueKind == JsonValueKind.Object ? t[0] : null;

    private static string? Tekst(JsonElement e, string nazwa) => e.TryGetProperty(nazwa, out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;

    private static (int?, string?) Pierwszy(JsonElement e, string kod, string opis)
    {
        var szczegoly = e.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Array
            ? string.Join(' ', d.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()))
            : string.Empty;
        return (e.TryGetProperty(kod, out var k) && k.TryGetInt32(out var n) ? n : null, $"{Tekst(e, opis)} {szczegoly}".Trim() is { Length: > 0 } t ? t : null);
    }

    private static FakturaWSesjiKsef Faktura(OdpFaktura f) => new(
        f.ReferenceNumber ?? string.Empty, f.InvoiceHash ?? string.Empty, f.Status?.Opis() ?? new StatusKsef(0, null), f.KsefNumber, f.AcquisitionDate,
        f.InvoicingMode == "Offline", f.Status?.Extensions?.GetValueOrDefault("originalSessionReferenceNumber"), f.Status?.Extensions?.GetValueOrDefault("originalKsefNumber"));

    // ---------- Odpowiedzi (tylko używane pola) ----------

    private sealed record OdpWyzwanie(string? Challenge, long TimestampMs);

    private sealed class OdpToken
    {
        public string Token { get; init; } = string.Empty;

        public DateTimeOffset ValidUntil { get; init; }
    }

    private sealed class OdpLogowanie
    {
        public string? ReferenceNumber { get; init; }

        public OdpToken? AuthenticationToken { get; init; }
    }

    private sealed class OdpTokeny
    {
        public OdpToken? AccessToken { get; init; }

        public OdpToken? RefreshToken { get; init; }
    }

    private sealed record OdpStatusInfo(int Code, string? Description, IReadOnlyList<string>? Details, Dictionary<string, string?>? Extensions)
    {
        public StatusKsef Opis() => new(Code, $"{Description} {string.Join(' ', Details ?? [])}".Trim() is { Length: > 0 } t ? t : null);
    }

    private sealed record OdpStatus(OdpStatusInfo? Status);

    private sealed record OdpSesja(string? ReferenceNumber, DateTimeOffset ValidUntil);

    private sealed record OdpReferencja(string? ReferenceNumber);

    private sealed record OdpFaktura(
        string? ReferenceNumber, string? KsefNumber, string? InvoiceHash, DateTimeOffset? AcquisitionDate, string? InvoicingMode, OdpStatusInfo? Status);

    private sealed record OdpFaktury(string? ContinuationToken, IReadOnlyList<OdpFaktura>? Invoices);
}
