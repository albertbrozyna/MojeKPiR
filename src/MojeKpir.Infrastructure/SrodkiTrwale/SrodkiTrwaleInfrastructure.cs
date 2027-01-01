using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SrodkiTrwale;
using MojeKpir.Infrastructure.Kpir;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.SrodkiTrwale;

public static class SrodkiTrwaleInfrastructureExtensions
{
    public static IServiceCollection AddSrodkiTrwaleInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ISrodekTrwalyRepository, SrodekTrwalyRepository>();
        services.AddScoped<IAutomatAmortyzacjiRepository, AutomatAmortyzacjiRepository>();
        services.AddSingleton<IKlasyfikacjaKst, KlasyfikacjaKstZZasobu>();
        return services;
    }
}

internal sealed class SrodekTrwalyConfiguration : IEntityTypeConfiguration<SrodekTrwaly>
{
    public void Configure(EntityTypeBuilder<SrodekTrwaly> builder)
    {
        builder.ToTable("srodki_trwale");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NumerInwentarzowy).HasMaxLength(SrodekTrwaly.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Nazwa).HasMaxLength(SrodekTrwaly.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.SymbolKst).HasMaxLength(8);
        builder.Property(x => x.DowodNabycia).HasMaxLength(SrodekTrwaly.MaksymalnaDlugoscDowodu);
        builder.Property(x => x.Metoda).HasMaxLength(64);
        builder.Property(x => x.Algorytm).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Wariant).HasMaxLength(64);
        builder.Property(x => x.WartoscPoczatkowa).HasPrecision(15, 2);
        builder.Property(x => x.StawkaWykazuProc).HasPrecision(7, 4);
        builder.Property(x => x.Wspolczynnik).HasPrecision(5, 2);
        builder.Property(x => x.StawkaProc).HasPrecision(7, 4);
        builder.Property(x => x.KosztZbycia).HasPrecision(15, 2);
        builder.Property(x => x.OtwarcieUmorzenie).HasPrecision(15, 2);
        builder.Property(x => x.OtwarcieWTymRoku).HasPrecision(15, 2);
        builder.Property(x => x.OtwarcieKoszt).HasPrecision(15, 2);
        builder.Property(x => x.OkresOdpisow).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Uwagi).HasMaxLength(SrodekTrwaly.MaksymalnaDlugoscUwag);
        builder.Property(x => x.OpisZbycia).HasMaxLength(SrodekTrwaly.MaksymalnaDlugoscDowodu);
        builder.Property(x => x.SposobNabycia).HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.PrzyczynaWykreslenia).HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.NumerKsefZbycia).HasMaxLength(SrodekTrwaly.MaksymalnaDlugoscNumeruKsef);
        builder.Property<List<ZmianaWartosciSrodka>>("_zmiany").HasColumnName("zmiany").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<ZmianaWartosciSrodka>(), JsonbLista.Porownywacz<ZmianaWartosciSrodka>()).IsRequired();
        builder.Property<List<OdpisAmortyzacyjny>>("_odpisy").HasColumnName("odpisy").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<OdpisAmortyzacyjny>(), JsonbLista.Porownywacz<OdpisAmortyzacyjny>()).IsRequired();
        builder.Property<List<string>>("_oswiadczenia").HasColumnName("oswiadczenia").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<string>(), JsonbLista.Porownywacz<string>()).IsRequired();
        builder.Ignore(x => x.Zmiany);
        builder.Ignore(x => x.Odpisy);
        builder.Ignore(x => x.Oswiadczenia);
        builder.Ignore(x => x.Wartosc);
        builder.Ignore(x => x.Umorzenie);
        builder.Ignore(x => x.Otwarcie);
        builder.Ignore(x => x.WartoscNetto);
        builder.Ignore(x => x.Zbyty);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.NumerInwentarzowy }).IsUnique();
        builder.HasCustomFields("ix_srodki_trwale_pola_wlasne_gin");
    }
}

internal sealed class AutomatAmortyzacjiConfiguration : IEntityTypeConfiguration<AutomatAmortyzacji>
{
    public void Configure(EntityTypeBuilder<AutomatAmortyzacji> builder)
    {
        builder.ToTable("amortyzacja_automat");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_amortyzacja_automat_firma");
    }
}

internal sealed class AutomatAmortyzacjiRepository(AppDbContext db) : IAutomatAmortyzacjiRepository
{
    public void Add(AutomatAmortyzacji automat) => db.Set<AutomatAmortyzacji>().Add(automat);

    public async Task<AutomatAmortyzacji?> GetAsync(CancellationToken cancellationToken) =>
        await db.Set<AutomatAmortyzacji>().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class SrodekTrwalyRepository(AppDbContext db) : ISrodekTrwalyRepository
{
    public void Add(SrodekTrwaly srodek) => db.Set<SrodekTrwaly>().Add(srodek);

    public void Remove(SrodekTrwaly srodek) => db.Set<SrodekTrwaly>().Remove(srodek);

    public async Task<SrodekTrwaly?> GetAsync(SrodekTrwalyId id, CancellationToken cancellationToken) =>
        await ZZawieszeniamiAsync(
            await db.Set<SrodekTrwaly>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SrodekTrwaly>> ListAsync(StatusSrodkaTrwalego? status, CancellationToken cancellationToken) =>
        await ZZawieszeniamiAsync(
            await db.Set<SrodekTrwaly>().AsNoTracking().Where(s => status == null || s.Status == status).OrderBy(s => s.NumerInwentarzowy).Take(5000)
                .ToListAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SrodekTrwaly>> DoAmortyzacjiAsync(DateOnly poczatekMiesiaca, CancellationToken cancellationToken) =>
        await ZZawieszeniamiAsync(
            await db.Set<SrodekTrwaly>().Where(s => s.PierwszyOdpis <= poczatekMiesiaca && (s.DataZbycia == null || s.DataZbycia >= poczatekMiesiaca))
                .OrderBy(s => s.NumerInwentarzowy).ToListAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    public async Task<SrodekTrwaly?> PoNumerzeAsync(string numer, CancellationToken cancellationToken) =>
        await ZZawieszeniamiAsync(
            await db.Set<SrodekTrwaly>().SingleOrDefaultAsync(s => s.NumerInwentarzowy == numer, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async Task<bool> NumerZajetyAsync(string numer, SrodekTrwalyId? pomin, CancellationToken cancellationToken) =>
        await db.Set<SrodekTrwaly>().AnyAsync(s => s.NumerInwentarzowy == numer && (pomin == null || s.Id != pomin), cancellationToken).ConfigureAwait(false);

    public async Task<decimal> SumaJednorazowychAsync(string metoda, int rok, SrodekTrwalyId? pomin, CancellationToken cancellationToken) =>
        await db.Set<SrodekTrwaly>().Where(s => s.Metoda == metoda && s.PierwszyOdpis.Year == rok && (pomin == null || s.Id != pomin))
            .SumAsync(s => s.WartoscPoczatkowa, cancellationToken).ConfigureAwait(false);

    private async Task<SrodekTrwaly?> ZZawieszeniamiAsync(SrodekTrwaly? srodek, CancellationToken cancellationToken)
    {
        await ZZawieszeniamiAsync(srodek is null ? [] : [srodek], cancellationToken).ConfigureAwait(false);
        return srodek;
    }

    private async Task<List<SrodekTrwaly>> ZZawieszeniamiAsync(List<SrodekTrwaly> srodki, CancellationToken cancellationToken)
    {
        if (srodki.Count > 0)
        {
            var okresy = await db.Set<UlgaFirmy>().AsNoTracking().Where(u => u.Rodzaj == ZawieszenieDzialalnosci.Rodzaj).ToListAsync(cancellationToken).ConfigureAwait(false);
            srodki.ForEach(s => s.UwzglednijZawieszenia(okresy));
        }

        return srodki;
    }
}

/// <summary>KŚT 2016 z zasobu <c>SrodkiTrwale/Dane/kst-2016.json</c> (wyciąg z rozporządzenia RM, Dz.U. 2016 poz. 1864 — skrypt scripts/zrodla-st/kst.py).</summary>
internal sealed class KlasyfikacjaKstZZasobu : IKlasyfikacjaKst
{
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web);
    private readonly HashSet<string> _symbole;

    public KlasyfikacjaKstZZasobu()
    {
        var zasob = typeof(KlasyfikacjaKstZZasobu).Assembly.GetManifestResourceNames().Single(n => n.EndsWith("kst-2016.json", StringComparison.Ordinal));
        using var strumien = typeof(KlasyfikacjaKstZZasobu).Assembly.GetManifestResourceStream(zasob)!;
        var dane = JsonSerializer.Deserialize<Plik>(strumien, Opcje)
            ?? throw new InvalidOperationException("Brak danych KŚT.");
        Wersja = dane.Wersja;
        Pozycje = [.. dane.Pozycje.Select(p => new PozycjaKst(p.Symbol, p.Nazwa))];
        _symbole = new HashSet<string>(Pozycje.Select(p => p.Symbol), StringComparer.Ordinal);
    }

    public string Wersja { get; }

    public IReadOnlyList<PozycjaKst> Pozycje { get; }

    public bool Istnieje(string symbol) => _symbole.Contains(symbol);

    private sealed record Plik(string Wersja, List<Wpis> Pozycje);

    private sealed record Wpis(string Symbol, string Nazwa);
}
