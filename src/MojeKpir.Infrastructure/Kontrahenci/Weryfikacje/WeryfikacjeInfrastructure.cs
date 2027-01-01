using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.KursyWalut;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kontrahenci.Weryfikacje;

public static class WeryfikacjeInfrastructureExtensions
{
    public static IServiceCollection AddWeryfikacjeInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IWeryfikacjaKontrahentaRepository, WeryfikacjaKontrahentaRepository>();
        services.AddSingleton<IWeryfikacjeMagazyn, WeryfikacjeMagazyn>();
        Klient<IBialaListaVatClient, BialaListaVatClient, BialaListaOptions>(services);
        Klient<IViesClient, ViesClient, ViesOptions>(services);
        return services;
    }

    private static void Klient<TPort, TKlient, TOptions>(IServiceCollection services)
        where TPort : class
        where TKlient : class, TPort
        where TOptions : UslugaOptions
    {
        services.AddKeyedSingleton(typeof(TOptions), (sp, _) => new CircuitBreakerState(sp.GetRequiredService<TimeProvider>()));
        services.AddHttpClient<TPort, TKlient>((sp, client) =>
            {
                var opcje = sp.GetRequiredService<IOptions<TOptions>>().Value;
                client.BaseAddress = Adres(opcje.BaseUrl);
                client.Timeout = TimeSpan.FromSeconds(((opcje.TimeoutSeconds + 2) * (opcje.MaksPonowien + 1)) + 5);
                client.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            .AddHttpMessageHandler(sp => new OdpornoscUslugi(sp.GetRequiredService<IOptions<TOptions>>().Value, sp.GetRequiredKeyedService<CircuitBreakerState>(typeof(TOptions))))
            .RemoveAllLoggers(); // domyślny dziennik HttpClient zapisuje pełny adres, a w nim NIP i numer rachunku
    }

    /// <summary>Adres usługi musi być HTTPS; wyjątkiem jest pętla zwrotna (atrapa na tym samym komputerze).</summary>
    public static Uri Adres(string adres) =>
        Uri.TryCreate(adres, UriKind.Absolute, out var u) && string.IsNullOrEmpty(u.UserInfo) && (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback))
            ? u.AbsoluteUri.EndsWith('/') ? u : new Uri(u.AbsoluteUri + "/")
            : throw new InvalidOperationException("Adres usługi weryfikacji musi być pełnym adresem HTTPS.");
}

/// <summary>Zapamiętana odpowiedź usługi — tabela globalna bez <c>tenant_id</c>: dane publiczne, a klucz to skrót zapytania.</summary>
internal sealed class WeryfikacjaCacheRecord
{
    public string Usluga { get; set; } = string.Empty;

    public string Klucz { get; set; } = string.Empty;

    public DateOnly Dzien { get; set; }

    public string Odpowiedz { get; set; } = string.Empty;

    public DateTimeOffset PobranoO { get; set; }
}

/// <summary>Liczba zapytań do usługi danego dnia — wspólna dla instancji, bo limit dotyczy adresu, z którego pyta.</summary>
internal sealed class WeryfikacjaLicznikRecord
{
    public string Usluga { get; set; } = string.Empty;

    public DateOnly Dzien { get; set; }

    public int Liczba { get; set; }
}

internal sealed class WeryfikacjaCacheConfiguration : IEntityTypeConfiguration<WeryfikacjaCacheRecord>
{
    public void Configure(EntityTypeBuilder<WeryfikacjaCacheRecord> builder)
    {
        builder.ToTable("weryfikacje_cache");
        builder.HasKey(x => new { x.Usluga, x.Klucz, x.Dzien });
        builder.Property(x => x.Usluga).HasMaxLength(40);
        builder.Property(x => x.Klucz).HasMaxLength(64);
        builder.Property(x => x.Odpowiedz).HasColumnType("jsonb");
        builder.HasIndex(x => x.Dzien);
    }
}

internal sealed class WeryfikacjaLicznikConfiguration : IEntityTypeConfiguration<WeryfikacjaLicznikRecord>
{
    public void Configure(EntityTypeBuilder<WeryfikacjaLicznikRecord> builder)
    {
        builder.ToTable("weryfikacje_liczniki");
        builder.HasKey(x => new { x.Usluga, x.Dzien });
        builder.Property(x => x.Usluga).HasMaxLength(40);
    }
}

internal sealed class WeryfikacjaKontrahentaConfiguration : IEntityTypeConfiguration<WeryfikacjaKontrahenta>
{
    public void Configure(EntityTypeBuilder<WeryfikacjaKontrahenta> builder)
    {
        builder.ToTable("weryfikacje_kontrahentow");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Wynik).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Zrodlo).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Identyfikator).HasMaxLength(WeryfikacjaKontrahenta.DlugoscIdentyfikatora);
        builder.Property(x => x.RachunekMaskowany).HasMaxLength(40);
        builder.Property(x => x.KodStatusu).HasMaxLength(WeryfikacjaKontrahenta.DlugoscTekstuZrodla);
        builder.Property(x => x.IdentyfikatorZapytania).HasMaxLength(WeryfikacjaKontrahenta.DlugoscTekstuZrodla);
        builder.Property(x => x.CzasZrodla).HasMaxLength(WeryfikacjaKontrahenta.DlugoscTekstuZrodla);
        builder.Property(x => x.Powod).HasMaxLength(64);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Kontrahent>().WithMany().HasForeignKey(x => x.KontrahentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId, x.WykonanoO });
    }
}

internal sealed class WeryfikacjaKontrahentaRepository(AppDbContext db) : IWeryfikacjaKontrahentaRepository
{
    public void Add(WeryfikacjaKontrahenta weryfikacja) => db.Set<WeryfikacjaKontrahenta>().Add(weryfikacja);

    public async Task<IReadOnlyList<WeryfikacjaKontrahenta>> ListAsync(KontrahentId kontrahentId, int limit, CancellationToken cancellationToken) =>
        await db.Set<WeryfikacjaKontrahenta>().AsNoTracking().Where(w => w.KontrahentId == kontrahentId)
            .OrderByDescending(w => w.WykonanoO).ThenByDescending(w => w.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<WeryfikacjaKontrahenta?> OstatniaRozstrzygnietaAsync(KontrahentId kontrahentId, RodzajWeryfikacji rodzaj, CancellationToken cancellationToken) =>
        await db.Set<WeryfikacjaKontrahenta>().AsNoTracking()
            .Where(w => w.KontrahentId == kontrahentId && w.Rodzaj == rodzaj && !w.Nieaktualna && w.Wynik != WynikWeryfikacji.Nieustalony)
            .OrderByDescending(w => w.NaDzien).ThenByDescending(w => w.WykonanoO).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> NiepotwierdzoneViesAsync(IReadOnlyCollection<string> numery, CancellationToken cancellationToken)
    {
        if (numery.Count == 0)
        {
            return [];
        }

        // Ten sam numer może mieć kilku kontrahentów, więc rozstrzyga ostatnie sprawdzenie numeru, a nie kontrahenta.
        var sprawdzenia = await db.Set<WeryfikacjaKontrahenta>().AsNoTracking()
            .Where(w => w.Rodzaj == RodzajWeryfikacji.Vies && numery.Contains(w.Identyfikator) && !w.Nieaktualna && w.Wynik != WynikWeryfikacji.Nieustalony)
            .Select(w => new { w.Identyfikator, w.Wynik, w.NaDzien, w.WykonanoO }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. sprawdzenia.GroupBy(w => w.Identyfikator, StringComparer.Ordinal)
                .Where(g => g.OrderByDescending(w => w.NaDzien).ThenByDescending(w => w.WykonanoO).First().Wynik == WynikWeryfikacji.Niepotwierdzony)
                .Select(g => g.Key).Order(StringComparer.Ordinal),
        ];
    }

    public async Task<bool> MaRachunekSpozaWykazuAsync(KontrahentId kontrahentId, CancellationToken cancellationToken) =>
        await db.Set<RachunekKontrahenta>().AnyAsync(r => r.KontrahentId == kontrahentId && r.StatusWeryfikacji == StatusRachunku.SpozaWykazu, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(KontrahentId Kontrahent, RachunekKontrahentaId Rachunek)>> DoSprawdzeniaAsync(DateOnly dzien, int limit, CancellationToken cancellationToken)
    {
        var zobowiazania = db.Set<Rozrachunek>()
            .Where(r => r.Rodzaj == RodzajRozrachunku.Zobowiazanie && r.KontrahentId != null && !r.Anulowany && r.Rozliczono < r.Kwota)
            .Select(r => r.KontrahentId!.Value);
        var wiersze = await (
                from r in db.Set<RachunekKontrahenta>()
                join k in db.Set<Kontrahent>() on r.KontrahentId equals k.Id
                where !k.Zarchiwizowany && k.RodzajIdentyfikatora == RodzajIdentyfikatora.Nip && r.NumerMaskowany.StartsWith("PL")
                    && (r.OstatniaWeryfikacja == null || r.OstatniaWeryfikacja < dzien)
                    && (r.StatusWeryfikacji == StatusRachunku.DoWeryfikacji || zobowiazania.Contains((Guid)(object)k.Id))
                orderby r.OstatniaWeryfikacja ?? DateOnly.MinValue, r.Id
                select new { r.KontrahentId, r.Id })
            .Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. wiersze.Select(w => (w.KontrahentId, w.Id))];
    }
}

/// <summary>Pamięć odpowiedzi i liczniki w osobnym połączeniu: niezależnie od transakcji komendy i bez blokowania innych firm na czas odpowiedzi usługi.</summary>
internal sealed class WeryfikacjeMagazyn(IServiceScopeFactory scopes) : IWeryfikacjeMagazyn
{
    public async Task<OdpowiedzZapamietana<T>?> OstatniaAsync<T>(string usluga, string klucz, DateOnly dzien, CancellationToken cancellationToken)
        where T : class
    {
        var r = await WBazieAsync(db => db.Set<WeryfikacjaCacheRecord>().AsNoTracking().Where(r => r.Usluga == usluga && r.Klucz == klucz && r.Dzien <= dzien)
            .OrderByDescending(r => r.Dzien).FirstOrDefaultAsync(cancellationToken)).ConfigureAwait(false);
        return r is not null && JsonSerializer.Deserialize<T>(r.Odpowiedz) is { } dane ? new OdpowiedzZapamietana<T>(dane, r.Dzien, r.PobranoO) : null;
    }

    public Task ZapiszAsync<T>(string usluga, string klucz, OdpowiedzZapamietana<T> odpowiedz, CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(odpowiedz);
        var tresc = JsonSerializer.Serialize(odpowiedz.Dane);
        return WBazieAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO weryfikacje_cache (usluga, klucz, dzien, odpowiedz, pobrano_o) VALUES ({usluga}, {klucz}, {odpowiedz.Dzien}, {tresc}::jsonb, {odpowiedz.PobranoO})
            ON CONFLICT (usluga, klucz, dzien) DO UPDATE SET odpowiedz = EXCLUDED.odpowiedz, pobrano_o = EXCLUDED.pobrano_o
            """, cancellationToken));
    }

    public async Task<bool> ZajmijZapytanieAsync(string usluga, DateOnly dzis, int limit, CancellationToken cancellationToken) =>
        limit > 0 && await WBazieAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO weryfikacje_liczniki (usluga, dzien, liczba) VALUES ({usluga}, {dzis}, 1)
            ON CONFLICT (usluga, dzien) DO UPDATE SET liczba = weryfikacje_liczniki.liczba + 1 WHERE weryfikacje_liczniki.liczba < {limit}
            """, cancellationToken)).ConfigureAwait(false) == 1;

    public Task WyczerpLimitAsync(string usluga, DateOnly dzis, int limit, CancellationToken cancellationToken) =>
        WBazieAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE weryfikacje_liczniki SET liczba = {limit} WHERE usluga = {usluga} AND dzien = {dzis} AND liczba < {limit}", cancellationToken));

    public Task UsunStarszeAsync(DateOnly przed, CancellationToken cancellationToken) =>
        WBazieAsync(db => db.Database.ExecuteSqlAsync(
            $"WITH l AS (DELETE FROM weryfikacje_liczniki WHERE dzien < {przed}) DELETE FROM weryfikacje_cache WHERE pobrano_o < {przed.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)}", cancellationToken));

    private async Task<T> WBazieAsync<T>(Func<AppDbContext, Task<T>> praca)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await praca(scope.ServiceProvider.GetRequiredService<AppDbContext>()).ConfigureAwait(false);
    }
}
