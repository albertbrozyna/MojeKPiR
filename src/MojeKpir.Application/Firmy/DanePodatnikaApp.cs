using System.Text.Json;
using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Firmy;

public interface IDanePodatnikaRepository
{
    void Add(DanePodatnika dane);

    Task<DanePodatnika?> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Dane podatnika jawne, na dzień (kod urzędu wg osi czasu) — do nagłówków JPK/deklaracji; tylko wewnątrz procesu, nie zwracane przez API bez uprawnienia.</summary>
public sealed record DanePodatnikaNaDzien(string? ImiePierwsze, string? Nazwisko, DateOnly? DataUrodzenia, string? KodUrzedu);

/// <summary>Kontrakt dla innych modułów (JPK, deklaracje): dane podatnika z profilu firmy (ADR-071).</summary>
public interface IDanePodatnikaQueries
{
    Task<DanePodatnikaNaDzien?> NaDzienAsync(DateOnly dzien, CancellationToken cancellationToken);

    /// <summary>Czy profil ma komplet danych do nagłówka (bez odszyfrowywania).</summary>
    Task<bool> KompletneAsync(CancellationToken cancellationToken);
}

public sealed record KodUrzeduDto(DateOnly ObowiazujeOd, string Kod);

public sealed record DanePodatnikaDto(
    [property: Wrazliwe] string? ImiePierwsze,
    [property: Wrazliwe] string? Nazwisko,
    [property: Wrazliwe] DateOnly? DataUrodzenia,
    string? KodUrzedu,
    DateOnly? KodUrzeduOd,
    IReadOnlyList<KodUrzeduDto> HistoriaKodowUrzedu,
    bool Kompletne)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "firma-podatnik";

    string IAuditSubject.ResourceId => "podatnik";
}

/// <summary>Zapis danych podatnika: dane osobowe (zastępowane) i opcjonalnie kod urzędu od dnia (dopisywany do osi czasu; domyślnie od dziś).</summary>
public sealed record ZapiszDanePodatnikaDane(
    [property: Wrazliwe] string? ImiePierwsze,
    [property: Wrazliwe] string? Nazwisko,
    [property: Wrazliwe] DateOnly? DataUrodzenia,
    string? KodUrzedu,
    DateOnly? KodUrzeduOd);

internal static class DanePodatnikaSupport
{
    public const string Purpose = "firma-podatnik";

    public static EncryptionContext Context(TenantId tenant, Guid id) => new(tenant, Purpose, id.ToString());

    private sealed record Jawne(string ImiePierwsze, string Nazwisko, DateOnly DataUrodzenia);

    public static string Serializuj(DaneOsobowePodatnika d) => JsonSerializer.Serialize(new Jawne(d.ImiePierwsze, d.Nazwisko, d.DataUrodzenia));

    public static async Task<DaneOsobowePodatnika?> OdszyfrujAsync(DanePodatnika d, IFieldEncryptor encryptor, CancellationToken ct)
    {
        if (d.DaneOsoboweZaszyfrowane is not { } szyfrogram)
        {
            return null;
        }

        var json = await encryptor.DecryptAsync(szyfrogram, Context(d.TenantId, d.Id.Value), ct).ConfigureAwait(false);
        var j = JsonSerializer.Deserialize<Jawne>(json)!;
        return new DaneOsobowePodatnika(j.ImiePierwsze, j.Nazwisko, j.DataUrodzenia);
    }

    public static async Task<DanePodatnikaDto> ToDtoAsync(DanePodatnika? d, IFieldEncryptor encryptor, DateOnly dzis, CancellationToken ct)
    {
        if (d is null)
        {
            return new DanePodatnikaDto(null, null, null, null, null, [], false);
        }

        var o = await OdszyfrujAsync(d, encryptor, ct).ConfigureAwait(false);
        var kod = d.KodUrzeduNaDzien(dzis);
        var od = d.KodyUrzedu.LastOrDefault(k => k.ObowiazujeOd <= dzis)?.ObowiazujeOd ?? (d.KodyUrzedu.Count > 0 ? d.KodyUrzedu[0].ObowiazujeOd : null);
        return new DanePodatnikaDto(
            o?.ImiePierwsze, o?.Nazwisko, o?.DataUrodzenia, kod, od, [.. d.KodyUrzedu.Select(k => new KodUrzeduDto(k.ObowiazujeOd, k.Kod))], o is not null && kod is not null);
    }
}

/// <summary>Dane osobowe podatnika (odszyfrowane) — osobne uprawnienie, nie należy do ról „tylko odczyt”.</summary>
[RequiresPermission("firma-podatnik.wglad")]
public sealed record PobierzDanePodatnika : IQuery<DanePodatnikaDto>, ITenantScoped;

internal sealed class PobierzDanePodatnikaHandler(IDanePodatnikaRepository repo, IFieldEncryptor encryptor, TimeProvider time)
    : IRequestHandler<PobierzDanePodatnika, Result<DanePodatnikaDto>>
{
    public async Task<Result<DanePodatnikaDto>> Handle(PobierzDanePodatnika request, CancellationToken cancellationToken)
    {
        var d = await repo.GetAsync(cancellationToken).ConfigureAwait(false);
        return await DanePodatnikaSupport.ToDtoAsync(d, encryptor, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("firma-podatnik.edycja")]
public sealed record ZapiszDanePodatnika(ZapiszDanePodatnikaDane Dane) : ICommand<DanePodatnikaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "firma-podatnik";

    string IAuditSubject.ResourceId => "podatnik";
}

public sealed class ZapiszDanePodatnikaValidator : AbstractValidator<ZapiszDanePodatnika>
{
    public ZapiszDanePodatnikaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.ImiePierwsze).NotEmpty().MaximumLength(DaneOsobowePodatnika.MaksymalnaDlugoscImienia).WithErrorCode("firma.podatnik_dane");
            RuleFor(x => x.Dane.Nazwisko).NotEmpty().MaximumLength(DaneOsobowePodatnika.MaksymalnaDlugoscNazwiska).WithErrorCode("firma.podatnik_dane");
            RuleFor(x => x.Dane.DataUrodzenia).NotNull().Must(d => d is null || d.Value.Year is >= 1900 and <= 2050).WithErrorCode("firma.podatnik_dane");
            RuleFor(x => x.Dane.KodUrzedu).Must(DanePodatnika.PoprawnyKodUrzedu).When(x => x.Dane.KodUrzedu is not null)
                .WithErrorCode("firma.podatnik_kod_urzedu").WithMessage("Kod urzędu skarbowego: cztery cyfry.");
            RuleFor(x => x.Dane.KodUrzeduOd).Must(d => d is null || d.Value.Year is >= 2000 and <= 2200).WithErrorCode("firma.podatnik_kod_urzedu");
        });
    }
}

internal sealed class ZapiszDanePodatnikaHandler(
    IDanePodatnikaRepository repo, IFieldEncryptor encryptor, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZapiszDanePodatnika, Result<DanePodatnikaDto>>
{
    public async Task<Result<DanePodatnikaDto>> Handle(ZapiszDanePodatnika request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var osobowe = DaneOsobowePodatnika.Utworz(d.ImiePierwsze, d.Nazwisko, d.DataUrodzenia);
        if (osobowe.IsFailure)
        {
            return osobowe.Error;
        }

        var teraz = time.GetUtcNow();
        var dzis = DateOnly.FromDateTime(teraz.UtcDateTime);
        var dane = await repo.GetAsync(cancellationToken).ConfigureAwait(false);
        if (dane is null)
        {
            dane = DanePodatnika.Utworz(new DanePodatnikaId(ids.NewId()), tenantId, teraz);
            repo.Add(dane);
        }

        if (d.KodUrzedu is { } kod)
        {
            var zmiana = dane.ZmienKodUrzedu(kod, d.KodUrzeduOd ?? dzis, teraz);
            if (zmiana.IsFailure)
            {
                return zmiana.Error;
            }
        }

        var szyfrogram = await encryptor.EncryptAsync(
            DanePodatnikaSupport.Serializuj(osobowe.Value), DanePodatnikaSupport.Context(tenantId, dane.Id.Value), cancellationToken).ConfigureAwait(false);
        dane.UstawDaneOsobowe(szyfrogram, teraz);
        return await DanePodatnikaSupport.ToDtoAsync(dane, encryptor, dzis, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class DanePodatnikaQueries(IDanePodatnikaRepository repo, IFieldEncryptor encryptor) : IDanePodatnikaQueries
{
    public async Task<DanePodatnikaNaDzien?> NaDzienAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var d = await repo.GetAsync(cancellationToken).ConfigureAwait(false);
        if (d is null)
        {
            return null;
        }

        var o = await DanePodatnikaSupport.OdszyfrujAsync(d, encryptor, cancellationToken).ConfigureAwait(false);
        return new DanePodatnikaNaDzien(o?.ImiePierwsze, o?.Nazwisko, o?.DataUrodzenia, d.KodUrzeduNaDzien(dzien));
    }

    public async Task<bool> KompletneAsync(CancellationToken cancellationToken) =>
        await repo.GetAsync(cancellationToken).ConfigureAwait(false) is { DaneOsoboweZaszyfrowane: not null, KodyUrzedu.Count: > 0 };
}

internal sealed class DanePodatnikaPermissionProvider : IPermissionProvider
{
    public string Modul => "Firmy";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("firma-podatnik", "wglad", "Wgląd w dane osobowe podatnika (imię, nazwisko, data urodzenia) i kod urzędu skarbowego"),
        new("firma-podatnik", "edycja", "Zmiana danych osobowych podatnika i kodu urzędu skarbowego"),
    ];
}

// ---------- Metadane formularza i układ ----------

public static class DanePodatnikaUklady
{
    public const string Formularz = "firma.podatnik.formularz";
}

/// <summary>Pola formularza danych podatnika (ograniczenia zgodne z <see cref="DaneOsobowePodatnika"/> i schematem JPK).</summary>
internal sealed class DanePodatnikaFieldMetadataProvider : IFieldMetadataProvider<DanePodatnikaDto>
{
    private const string Sekcja = "firma.podatnik.sekcja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DanePodatnikaDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("firma-podatnik.edycja");
        return
        [
            new("imiePierwsze", FieldTypes.Text, "firma.podatnik.pole.imie", 10, Sekcja, Required: true, MaxLength: DaneOsobowePodatnika.MaksymalnaDlugoscImienia, Editable: e),
            new("nazwisko", FieldTypes.Text, "firma.podatnik.pole.nazwisko", 20, Sekcja, Required: true, MaxLength: DaneOsobowePodatnika.MaksymalnaDlugoscNazwiska, Editable: e),
            new("dataUrodzenia", FieldTypes.Date, "firma.podatnik.pole.data_urodzenia", 30, Sekcja, Required: true, Editable: e),
            new("kodUrzedu", FieldTypes.Text, "firma.podatnik.pole.kod_urzedu", 40, Sekcja, Required: true, MinLength: 4, MaxLength: 4, Pattern: "^[0-9]{4}$", Editable: e),
            new("kodUrzeduOd", FieldTypes.Date, "firma.podatnik.pole.kod_urzedu_od", 50, Sekcja, Editable: e),
        ];
    }
}

internal sealed class DanePodatnikaFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DanePodatnikaDto>(katalog)
{
    public override string Klucz => DanePodatnikaUklady.Formularz;

    public override string Nazwa => "Firma — dane podatnika";

    public override string WymaganeUprawnienie => "firma-podatnik.wglad";
}

public sealed record MetadaneFormularzaPodatnika(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad = null);

[RequiresPermission("firma-podatnik.wglad")]
public sealed record MetadaneFormularzaPodatnikaZapytanie : IQuery<MetadaneFormularzaPodatnika>, ITenantScoped;

internal sealed class MetadaneFormularzaPodatnikaHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaPodatnikaZapytanie, Result<MetadaneFormularzaPodatnika>>
{
    public async Task<Result<MetadaneFormularzaPodatnika>> Handle(MetadaneFormularzaPodatnikaZapytanie request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            DanePodatnikaUklady.Formularz, catalog.Fields(new FormMetadataContext<DanePodatnikaDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new MetadaneFormularzaPodatnika(pola, uklad);
    }
}
