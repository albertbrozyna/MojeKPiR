using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Application.Jpk;
using MojeKpir.Domain.Jpk;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Xml;

namespace MojeKpir.Infrastructure.Jpk;

public static class JpkInfrastructureExtensions
{
    public static IServiceCollection AddJpkInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IPlikJpkRepository, PlikJpkRepository>();
        services.AddSingleton<IJpkSchemaValidator, XsdJpkSchemaValidator>();
        services.AddSingleton<IWalidatorXsd, WalidatorXsd>();
        return services;
    }
}

/// <summary>Walidacja XSD oficjalnymi schematami MF (<c>schemas/jpk/{rodzina}/{wersja}</c>, kod schematu np. <c>PKPIR/3</c>) z numerem wiersza księgi lub ewidencji.</summary>
internal sealed class XsdJpkSchemaValidator : IJpkSchemaValidator
{
    private const string Obszar = "jpk/";
    private const long MaksymalnaLiczbaZnakow = 500_000_000;

    /// <summary>Element wiersza → element z jego liczbą porządkową (wiersze księgi i ewidencji VAT).</summary>
    private static readonly Dictionary<string, string> Wiersze = new(StringComparer.Ordinal)
    {
        ["PKPIRWiersz"] = "K_1", ["SprzedazWiersz"] = "LpSprzedazy", ["ZakupWiersz"] = "LpZakupu", ["EWPWiersz"] = "K_1",
    };

    public bool Obsluguje(string kodSchematu) => ZestawySchematow.Zawiera(Obszar + kodSchematu);

    public IReadOnlyList<BladSchematuJpk> Waliduj(string kodSchematu, string tresc)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        XDocument dokument;
        try
        {
            using var tekst = new StringReader(tresc);
            dokument = BezpiecznyXml.Wczytaj(tekst, MaksymalnaLiczbaZnakow);
        }
        catch (XmlException e)
        {
            return [new BladSchematuJpk(e.LineNumber, e.LinePosition, null, e.Message)];
        }

        var bledy = new List<BladSchematuJpk>();
        ZestawySchematow.Waliduj(Obszar + kodSchematu, dokument, (sender, args) =>
        {
            var info = sender as IXmlLineInfo;
            bledy.Add(new BladSchematuJpk(info?.LineNumber ?? 0, info?.LinePosition ?? 0, NumerWiersza(sender), args.Message));
        });
        return bledy;
    }

    /// <summary>Liczba porządkowa wiersza, w którym wystąpił błąd (element wiersza lub jego potomek).</summary>
    private static int? NumerWiersza(object? sender)
    {
        var wiersz = (sender as XObject) is { } o ? (o as XElement ?? o.Parent)?.AncestorsAndSelf().FirstOrDefault(e => Wiersze.ContainsKey(e.Name.LocalName)) : null;
        var lp = wiersz?.Elements().FirstOrDefault(e => e.Name.LocalName == Wiersze[wiersz.Name.LocalName])?.Value;
        return int.TryParse(lp, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
    }
}

internal sealed class PlikJpkConfiguration : IEntityTypeConfiguration<PlikJpk>
{
    private static readonly ValueConverter<List<string>, string> Konwerter = new(
        l => System.Text.Json.JsonSerializer.Serialize(l, (System.Text.Json.JsonSerializerOptions?)null),
        s => System.Text.Json.JsonSerializer.Deserialize<List<string>>(s, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>());

    private static readonly ValueComparer<List<string>> Porownywacz = new(
        (a, b) => a!.SequenceEqual(b!),
        l => l.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
        l => l.ToList());

    public void Configure(EntityTypeBuilder<PlikJpk> builder)
    {
        builder.ToTable("pliki_jpk");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasMaxLength(16);
        builder.Property(x => x.KodSystemowy).HasMaxLength(32);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Tresc).HasColumnType("text");
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.Property(x => x.SumaPrzychodow).HasPrecision(18, 2);
        builder.Property(x => x.NumerReferencyjny).HasMaxLength(PlikJpk.MaksymalnaDlugoscNumeruReferencyjnego);
        builder.Property<List<string>>("_ostrzezenia").HasColumnName("ostrzezenia").HasColumnType("jsonb").HasConversion(Konwerter, Porownywacz).IsRequired();
        builder.Ignore(x => x.Ostrzezenia);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rodzaj, x.Rok, x.WygenerowanoO });
    }
}

internal sealed class PlikJpkRepository(AppDbContext db) : IPlikJpkRepository
{
    public void Add(PlikJpk plik) => db.Set<PlikJpk>().Add(plik);

    public async Task<PlikJpk?> GetAsync(PlikJpkId id, CancellationToken cancellationToken) =>
        await db.Set<PlikJpk>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PlikJpkDto>> ListAsync(string? rodzaj, int? rok, CancellationToken cancellationToken)
    {
        var zapytanie = db.Set<PlikJpk>().AsNoTracking().AsQueryable();
        if (rodzaj is not null)
        {
            zapytanie = zapytanie.Where(p => p.Rodzaj == rodzaj);
        }

        if (rok is not null)
        {
            zapytanie = zapytanie.Where(p => p.Rok == rok);
        }

        var lista = await zapytanie.OrderByDescending(p => p.WygenerowanoO).ThenByDescending(p => p.Id).Take(200)
            .Select(p => new
            {
                p.Id, p.Rodzaj, p.KodSystemowy, p.CelZlozenia, p.DataOd, p.DataDo, p.Rok, p.Status, p.Sha256, p.RozmiarBajtow, p.LiczbaWierszy, p.SumaPrzychodow,
                Ostrzezenia = EF.Property<List<string>>(p, "_ostrzezenia"), p.WygenerowanoO, p.ZatwierdzonoO, p.WyslanoO, p.DataWyslania, p.NumerReferencyjny, p.ZastapionoO,
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. lista.Select(p => new PlikJpkDto(
            p.Id.Value, p.Rodzaj, p.KodSystemowy, p.CelZlozenia, p.DataOd, p.DataDo, p.Rok, p.Status.ToString(), p.Sha256, p.RozmiarBajtow, p.LiczbaWierszy,
            p.SumaPrzychodow, p.Ostrzezenia, p.WygenerowanoO, p.ZatwierdzonoO, p.WyslanoO, p.DataWyslania, p.NumerReferencyjny, p.ZastapionoO))];
    }

    public async Task<IReadOnlyList<PlikJpk>> NiewyslaneAsync(string rodzaj, DateOnly dataOd, DateOnly dataDo, byte cel, CancellationToken cancellationToken) =>
        await db.Set<PlikJpk>().Where(p => p.Rodzaj == rodzaj && p.DataOd == dataOd && p.DataDo == dataDo && p.CelZlozenia == cel
                && (p.Status == StatusPlikuJpk.Wygenerowany || p.Status == StatusPlikuJpk.Zatwierdzony))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PlikJpk>> WyslaneAsync(string rodzaj, int rok, CancellationToken cancellationToken) =>
        await db.Set<PlikJpk>().AsNoTracking().Where(p => p.Rodzaj == rodzaj && p.Rok == rok && p.Status == StatusPlikuJpk.Wyslany)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
