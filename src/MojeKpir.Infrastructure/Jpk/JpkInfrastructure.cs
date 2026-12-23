using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Jpk;
using MojeKpir.Domain.Jpk;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Jpk;

public static class JpkInfrastructureExtensions
{
    public static IServiceCollection AddJpkInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IPlikJpkRepository, PlikJpkRepository>();
        services.AddSingleton<IJpkSchemaValidator, XsdJpkSchemaValidator>();
        return services;
    }
}

/// <summary>
/// Walidacja XSD oficjalnymi schematami MF wbudowanymi w assembly (<c>schemas/jpk/{rodzina}/{wersja}</c>, kod schematu np. <c>PKPIR/3</c>).
/// Importy i include wskazują adresy <c>http://crd.gov.pl/…</c> — rozwiązywane do wbudowanych plików po nazwie, bez dostępu do sieci.
/// </summary>
internal sealed class XsdJpkSchemaValidator : IJpkSchemaValidator
{
    private const string Prefiks = "schemas/jpk/";

    private static readonly Assembly Zasoby = typeof(XsdJpkSchemaValidator).Assembly;

    private readonly Lazy<IReadOnlyDictionary<string, string>> _glowne = new(WyznaczGlowne);

    private readonly Dictionary<string, Lazy<XmlSchemaSet>> _zestawy = [];

    private readonly object _blokada = new();

    public bool Obsluguje(string kodSchematu) => _glowne.Value.ContainsKey(kodSchematu);

    public IReadOnlyList<BladSchematuJpk> Waliduj(string kodSchematu, string tresc)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        var zestaw = Zestaw(kodSchematu);
        XDocument dokument;
        try
        {
            dokument = XDocument.Parse(tresc, System.Xml.Linq.LoadOptions.SetLineInfo);
        }
        catch (XmlException e)
        {
            return [new BladSchematuJpk(e.LineNumber, e.LinePosition, null, e.Message)];
        }

        var bledy = new List<BladSchematuJpk>();
        dokument.Validate(zestaw, (sender, args) =>
        {
            var info = sender as IXmlLineInfo;
            bledy.Add(new BladSchematuJpk(info?.LineNumber ?? 0, info?.LinePosition ?? 0, NumerWiersza(sender), args.Message));
        });
        return bledy;
    }

    /// <summary>Element wiersza → element z jego liczbą porządkową (wiersze księgi i ewidencji VAT).</summary>
    private static readonly Dictionary<string, string> Wiersze = new(StringComparer.Ordinal)
    {
        ["PKPIRWiersz"] = "K_1", ["SprzedazWiersz"] = "LpSprzedazy", ["ZakupWiersz"] = "LpZakupu",
    };

    /// <summary>Liczba porządkowa wiersza, w którym wystąpił błąd (element wiersza lub jego potomek).</summary>
    private static int? NumerWiersza(object? sender)
    {
        var wiersz = (sender as XObject) is { } o ? (o as XElement ?? o.Parent)?.AncestorsAndSelf().FirstOrDefault(e => Wiersze.ContainsKey(e.Name.LocalName)) : null;
        var lp = wiersz?.Elements().FirstOrDefault(e => e.Name.LocalName == Wiersze[wiersz.Name.LocalName])?.Value;
        return int.TryParse(lp, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private XmlSchemaSet Zestaw(string kodSchematu)
    {
        Lazy<XmlSchemaSet> lazy;
        lock (_blokada)
        {
            if (!_zestawy.TryGetValue(kodSchematu, out lazy!))
            {
                lazy = new Lazy<XmlSchemaSet>(() => Zbuduj(kodSchematu));
                _zestawy[kodSchematu] = lazy;
            }
        }

        return lazy.Value;
    }

    private XmlSchemaSet Zbuduj(string kodSchematu)
    {
        if (!_glowne.Value.TryGetValue(kodSchematu, out var zasob))
        {
            throw new InvalidOperationException($"Nieznany schemat JPK '{kodSchematu}'.");
        }

        var katalog = zasob[..(zasob.LastIndexOf('/') + 1)];
        var zestaw = new XmlSchemaSet { XmlResolver = new WbudowanyResolver(katalog) };
        using var strumien = Zasoby.GetManifestResourceStream(zasob)!;
        using var czytnik = XmlReader.Create(strumien, new XmlReaderSettings { XmlResolver = new WbudowanyResolver(katalog), DtdProcessing = DtdProcessing.Prohibit });
        zestaw.Add(null, czytnik);
        zestaw.Compile();
        return zestaw;
    }

    /// <summary>Kod schematu <c>RODZINA/WERSJA</c> → zasób schematu głównego (plik <c>Schemat_*.xsd</c> w katalogu wersji).</summary>
    private static Dictionary<string, string> WyznaczGlowne()
    {
        var wynik = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var nazwa in Zasoby.GetManifestResourceNames().Where(n => n.StartsWith(Prefiks, StringComparison.Ordinal) && n.EndsWith(".xsd", StringComparison.Ordinal)))
        {
            var znormalizowana = nazwa.Replace('\\', '/');
            var czesci = znormalizowana[Prefiks.Length..].Split('/');
            if (czesci.Length == 3 && czesci[2].StartsWith("Schemat_", StringComparison.Ordinal))
            {
                wynik[$"{czesci[0]}/{czesci[1]}"] = nazwa;
            }
        }

        return wynik;
    }

    private sealed class WbudowanyResolver(string katalog) : XmlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            var plik = Path.GetFileName(absoluteUri.IsAbsoluteUri ? absoluteUri.AbsolutePath : absoluteUri.OriginalString);
            var zasob = Zasoby.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/').EndsWith(katalog + plik, StringComparison.Ordinal) && n.Replace('\\', '/').StartsWith(katalog, StringComparison.Ordinal))
                ?? throw new FileNotFoundException($"Brak wbudowanego pliku schematu '{plik}'.");
            return Zasoby.GetManifestResourceStream(zasob);
        }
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
