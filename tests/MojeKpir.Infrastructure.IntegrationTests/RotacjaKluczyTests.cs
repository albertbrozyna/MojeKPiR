using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Identity;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing.Postgres;
using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>
/// Rotacja kluczy (O-14a-4): KEK, DEK, podpis JWT i Data Protection. Kolumny z szyfrogramem sprawdzane są wszystkie, na wierszach zbudowanych z katalogu bazy;
/// dane zapisane przez samą aplikację sprawdza dodatkowo <c>KontrolaSzyfrogramow</c> po każdej klasie testów API.
/// </summary>
public sealed class RotacjaKluczyTests : IAsyncLifetime
{
    private readonly string _katalog = Path.Combine(Path.GetTempPath(), "mojekpir-rotacja-" + Guid.CreateVersion7().ToString("N"));

    /// <summary>Osobna baza na test: klucze instancji (systemowy DEK, JWT, Data Protection) są wspólne dla całej bazy.</summary>
    private readonly PostgresFixture _baza = new();

    public ValueTask InitializeAsync() => _baza.InitializeAsync();

    public ValueTask DisposeAsync() => _baza.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Cel szyfrowania (AAD) każdej kolumny. Wartości są zapisane na stałe celowo: zmiana celu w kodzie odcina istniejące dane, więc musi zapalić ten test.
    /// </summary>
    private static readonly Dictionary<string, string> Cele = new(StringComparer.Ordinal)
    {
        ["agent_sesje.plan"] = "agent-plan",
        ["agent_sesje.transkrypt"] = "agent-transkrypt",
        ["akcje_wlasne.sekret_zaszyfrowany"] = "akcja-wlasna-sekret",
        ["firma_dane_podatnika.dane_osobowe_zaszyfrowane"] = "firma-podatnik",
        ["firma_rachunki.iban_zaszyfrowany"] = "firma-rachunek",
        ["kontrahent_rachunki.numer_zaszyfrowany"] = "kontrahent-rachunek",
        ["ksef_certyfikaty_offline.poswiadczenie_zaszyfrowane"] = "ksef.certyfikat_offline",
        ["ksef_polaczenia.poswiadczenie_zaszyfrowane"] = "ksef.poswiadczenie",
        ["mfa_konfiguracje.sekret_zaszyfrowany"] = "mfa-totp",
        ["ocr_zadania.wynik_zaszyfrowany"] = "ocr-wynik",
        ["paczki_pliki.tresc_zaszyfrowana"] = "przelew-plik",
        ["paczki_pozycje.rachunek_zaszyfrowany"] = "przelew-rachunek",
        ["przelewy_ustawienia.rachunek_zus_zaszyfrowany"] = "przelew-rachunek-zus",
        ["transakcje_bankowe.kontrahent_iban_zaszyfrowany"] = "wyciagi-iban",
        ["webhooki_subskrypcje.sekret_zaszyfrowany"] = "webhook-sekret",
        ["zalaczniki_wersje.klucz_pliku_zaszyfrowany"] = "zalacznik-klucz",
        ["zlecenia_raportu_zgodnosci.klucz_podpisu_zaszyfrowany"] = "raport-zgodnosci-klucz",
    };

    private ServiceProvider Uslugi(TimeProvider? czas = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:App"] = _baza.AppConnectionString,
            ["Keys:Local:Path"] = Path.Combine(_katalog, "kek.bin"),
        }).Build();
        var catalog = ModuleCatalog.Create(config, typeof(RotacjaKluczyTests).Assembly);
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        if (czas is not null)
        {
            services.AddSingleton(czas);
        }

        services.AddApplication(config, catalog);
        services.AddInfrastructure(config, catalog);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Kazda_kolumna_z_szyfrogramem_przechodzi_na_nowy_klucz_i_daje_sie_odczytac()
    {
        await using var sp = Uslugi();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var rotacja = sp.GetRequiredService<IDekRotation>();
        var reencryptory = sp.GetServices<IReencryptable>().ToList();
        var hosty = HostyPolWlasnych(sp);

        var zgloszone = reencryptory.SelectMany(r => r.Kolumny).ToList();
        zgloszone.ShouldBeUnique();
        zgloszone.Order(StringComparer.Ordinal).ShouldBe(Cele.Keys.Concat(hosty.Keys.Select(t => t + ".pola_wlasne")).Order(StringComparer.Ordinal), "nowa kolumna z szyfrogramem — dopisz jej cel (AAD) do testu");

        await using var owner = new NpgsqlConnection(_baza.OwnerConnectionString);
        await owner.OpenAsync(Ct);
        await SyntetyczneWiersze.PrzygotujAsync(owner, Ct);

        var firma = new TenantId(Guid.CreateVersion7());
        var systemowe = reencryptory.Where(r => r.Systemowe).SelectMany(r => r.Kolumny).ToHashSet();
        var wiersze = new List<(string Tabela, string Kolumna, Guid Id, EncryptionContext Kontekst)>();
        foreach (var grupa in zgloszone.Select(k => k.Split('.')).GroupBy(k => k[0], k => k[1]))
        {
            var id = Guid.CreateVersion7();
            var wartosci = Wartosci(sp, grupa.Key);
            foreach (var klucz in wartosci.Keys.Where(k => k is "id" or "user_id").ToList())
            {
                wartosci[klucz] = $"'{id}'";
            }

            var sha = new string('a', 64);
            if (grupa.Key == "zalaczniki_wersje")
            {
                wartosci["sha256"] = wartosci["klucz_obiektu"] = $"'{sha}'";
            }

            foreach (var kolumna in grupa)
            {
                var pelna = $"{grupa.Key}.{kolumna}";
                var system = systemowe.Contains(pelna);
                var kontekst = hosty.TryGetValue(grupa.Key, out var typ) && kolumna == "pola_wlasne"
                    ? new EncryptionContext(firma, "pole-wlasne", $"{typ}:{id}:tajne")
                    : new EncryptionContext(system ? null : firma, Cele[pelna], grupa.Key == "zalaczniki_wersje" ? sha : id.ToString());
                var szyfrogram = await encryptor.EncryptAsync("tajne-" + pelna, kontekst, Ct);
                wartosci[kolumna] = kolumna == "pola_wlasne" ? $"jsonb_build_object('tajne', jsonb_build_object('$enc', '{szyfrogram}'))" : $"'{szyfrogram}'";
                wiersze.Add((grupa.Key, kolumna, id, kontekst));
            }

            if (wartosci.ContainsKey("tenant_id"))
            {
                wartosci["tenant_id"] = $"'{firma.Value}'";
            }

            await SyntetyczneWiersze.WykonajAsync(owner, $"ALTER TABLE {grupa.Key} NO FORCE ROW LEVEL SECURITY", Ct);
            await SyntetyczneWiersze.WykonajAsync(owner, await SyntetyczneWiersze.InsertAsync(owner, grupa.Key, wartosci, 1, Ct), Ct);
        }

        (await rotacja.RotateAsync(firma, Ct)).ShouldBe(2);
        (await rotacja.RotateAsync(null, Ct)).ShouldBe(2);
        using (var scope = sp.CreateScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<ReencryptionRunner>();
            (await runner.RunAsync(firma, 1, Ct)).ShouldBeGreaterThan(0);
            (await runner.RunAsync(null, 1, Ct)).ShouldBe(systemowe.Count);
        }

        foreach (var (tabela, kolumna, id, kontekst) in wiersze)
        {
            var klucz = tabela == "mfa_konfiguracje" ? "user_id" : "id";
            await using var command = new NpgsqlCommand($"SELECT {kolumna}::text FROM {tabela} WHERE {klucz} = '{id}'", owner);
            var tekst = (string)(await command.ExecuteScalarAsync(Ct))!;
            var szyfrogram = kolumna == "pola_wlasne" ? System.Text.RegularExpressions.Regex.Match(tekst, "v1\\.[^\"]+").Value : tekst;
            szyfrogram.ShouldStartWith("v1.2.", customMessage: $"{tabela}.{kolumna} został na starym kluczu");
            (await encryptor.DecryptAsync(szyfrogram, kontekst, Ct)).ShouldBe($"tajne-{tabela}.{kolumna}");
        }
    }

    [Fact]
    public async Task Rotacja_KEK_owija_klucze_na_nowo_i_jest_widoczna_w_innej_instancji()
    {
        await using var pierwsza = Uslugi();
        await using var druga = Uslugi();
        var firma = new TenantId(Guid.CreateVersion7());
        var kontekst = new EncryptionContext(firma, "cel", "r");
        var szyfrogram = await pierwsza.GetRequiredService<IFieldEncryptor>().EncryptAsync("dane", kontekst, Ct);
        druga.GetRequiredService<IKeyProvider>().CurrentVersion.ShouldBe(1);

        pierwsza.GetRequiredService<IKeyProvider>().Rotate().ShouldBe(2);
        (await pierwsza.GetRequiredService<IDekRotation>().RewrapAsync(firma, Ct)).ShouldBeFalse();

        // Druga instancja ma w pamięci stary plik, a klucz DEK w bazie jest już owinięty nową wersją.
        druga.GetRequiredService<IKeyProvider>().CurrentVersion.ShouldBe(2);
        (await druga.GetRequiredService<IFieldEncryptor>().DecryptAsync(szyfrogram, kontekst, Ct)).ShouldBe("dane");
        await using var owner = new NpgsqlConnection(_baza.OwnerConnectionString);
        await owner.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"SELECT set_config('app.current_tenant', '{firma.Value}', false); SELECT kek_wersja FROM encryption_keys WHERE tenant_id = '{firma.Value}'", owner);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        await reader.NextResultAsync(Ct);
        await reader.ReadAsync(Ct);
        reader.GetInt32(0).ShouldBe(2);

        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(Path.Combine(_katalog, "kek.bin")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task Rownolegle_rotacje_KEK_z_dwoch_instancji_nie_gubia_wersji()
    {
        await using var pierwsza = Uslugi();
        await using var druga = Uslugi();
        var (a, b) = (pierwsza.GetRequiredService<IKeyProvider>(), druga.GetRequiredService<IKeyProvider>());
        var klucz = RandomNumberGenerator.GetBytes(32);
        a.CurrentVersion.ShouldBe(1);

        var wersje = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => (i % 2 == 0 ? a : b).Rotate(), Ct)));

        wersje.Order().ShouldBe(Enumerable.Range(2, 10));
        a.CurrentVersion.ShouldBe(11);
        var (owiniety, wersja) = a.WrapKey(klucz);
        wersja.ShouldBe(11);
        b.UnwrapKey(owiniety, wersja).ShouldBe(klucz);
    }

    [Fact]
    public async Task Uniewaznienie_kluczy_Data_Protection_wymienia_klucz_JWT_a_KEK_i_dane_zostaja()
    {
        var firma = new TenantId(Guid.CreateVersion7());
        var kontekst = new EncryptionContext(firma, "cel", "r");
        string szyfrogram;
        string staryKluczJwt;
        byte[] zeton;
        await using (var sp = Uslugi())
        {
            szyfrogram = await sp.GetRequiredService<IFieldEncryptor>().EncryptAsync("dane", kontekst, Ct);
            staryKluczJwt = sp.GetRequiredService<JwtKeyProvider>().SigningCredentials.Key.KeyId;
            zeton = sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("proba").Protect([1, 2, 3]);
            sp.GetRequiredService<IInstanceKeyRevocation>().RevokeAll();
        }

        for (var restart = 0; restart < 2; restart++)
        {
            await using var sp = Uslugi();
            Should.Throw<CryptographicException>(() => sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("proba").Unprotect(zeton));
            var jwt = sp.GetRequiredService<JwtKeyProvider>();
            jwt.SigningCredentials.Key.KeyId.ShouldNotBe(staryKluczJwt);
            jwt.ValidationKeys.ShouldNotContain(k => k.KeyId == staryKluczJwt, "token podpisany kluczem sprzed incydentu nadal byłby ważny");
            jwt.ValidationKeys.Count.ShouldBe(1, "drugi start używa klucza utworzonego przy pierwszym");
            (await sp.GetRequiredService<IFieldEncryptor>().DecryptAsync(szyfrogram, kontekst, Ct)).ShouldBe("dane");
        }
    }

    [Fact]
    public async Task Planowa_rotacja_klucza_JWT_zostawia_poprzedni_do_weryfikacji_przez_jeden_okres()
    {
        var czas = new FakeTimeProvider(TimeProvider.System.GetUtcNow().AddYears(1));
        await using var sp = Uslugi(czas);
        var jwt = sp.GetRequiredService<JwtKeyProvider>();
        var pierwszy = jwt.SigningCredentials.Key.KeyId;

        czas.Advance(TimeSpan.FromDays(31));
        var drugi = jwt.SigningCredentials.Key.KeyId;
        drugi.ShouldNotBe(pierwszy);
        jwt.ValidationKeys.Select(k => k.KeyId).ShouldBe([drugi, pierwszy]);

        czas.Advance(TimeSpan.FromDays(30));
        jwt.ValidationKeys.ShouldNotContain(k => k.KeyId == pierwszy);
    }

    /// <summary>Tabela → typ encji w polach własnych.</summary>
    private static Dictionary<string, string> HostyPolWlasnych(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<AppDbContext>().Model;
        return scope.ServiceProvider.GetServices<ICustomFieldsHost>().ToDictionary(h => model.FindEntityType(h.EntityClrType)!.GetTableName()!, h => h.EntityType);
    }

    /// <summary>Wartości, które EF potrafi odczytać: wyliczenia zapisane tekstem dostają pierwszą nazwę, klucz i firma — miejsce do uzupełnienia.</summary>
    private static Dictionary<string, string> Wartosci(ServiceProvider sp, string tabela)
    {
        using var scope = sp.CreateScope();
        var wynik = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var typ in scope.ServiceProvider.GetRequiredService<AppDbContext>().Model.GetEntityTypes().Where(t => t.GetTableName() == tabela))
        {
            foreach (var p in typ.GetProperties().Where(p => !p.IsNullable))
            {
                var kolumna = p.GetColumnName(StoreObjectIdentifier.Table(tabela))!;
                if (kolumna is "id" or "tenant_id" or "user_id")
                {
                    wynik[kolumna] = "NULL";
                }
                else if (p.ClrType.IsEnum && p.GetTypeMapping().Converter?.ProviderClrType == typeof(string))
                {
                    wynik[kolumna] = $"'{Enum.GetNames(p.ClrType)[0]}'";
                }
                else if (p.GetColumnType() == "jsonb" && p.ClrType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(p.ClrType)
                    && !p.ClrType.Name.Contains("Dictionary", StringComparison.Ordinal))
                {
                    wynik[kolumna] = "'[]'";
                }
            }
        }

        return wynik;
    }
}
