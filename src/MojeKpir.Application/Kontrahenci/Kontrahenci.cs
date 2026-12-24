using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.PolaWlasne.Hosts;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Money;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kontrahenci;

public sealed record AdresDto(string? Ulica, string? NrBudynku, string? NrLokalu, string? KodPocztowy, string? Miejscowosc, string Kraj)
{
    internal static AdresDto? Z(Adres? a) => a is null ? null : new(a.Ulica, a.NrBudynku, a.NrLokalu, a.KodPocztowy, a.Miejscowosc, a.Kraj.Value);

    internal Result<Adres> DoDomeny()
    {
        var kraj = KodKraju.Create(Kraj);
        return kraj.IsFailure ? kraj.Error : Adres.Create(Ulica, NrBudynku, NrLokalu, KodPocztowy, Miejscowosc, kraj.Value);
    }
}

public sealed record KontrahentDane(
    RodzajKontrahenta Rodzaj, RodzajIdentyfikatora RodzajIdentyfikatora, string? Identyfikator, string? KrajIdentyfikatora, string? Nazwa,
    AdresDto? Adres, string? Kraj, string? Email, string? Telefon, bool Dostawca, bool Odbiorca, int? DomyslnyTerminPlatnosciDni, string? Notatki,
    IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null)
{
    internal Result<DaneKontrahenta> DoDomeny()
    {
        var adres = Adres?.DoDomeny();
        return adres is { IsFailure: true } blad
            ? blad.Error
            : new DaneKontrahenta(
                Rodzaj, RodzajIdentyfikatora, Identyfikator, KrajIdentyfikatora, Nazwa ?? string.Empty, adres?.Value, Kraj ?? "PL",
                Email, Telefon, Dostawca, Odbiorca, DomyslnyTerminPlatnosciDni, Notatki);
    }
}

public sealed record KontrahentDto(
    Guid Id, string Rodzaj, string RodzajIdentyfikatora, string? Identyfikator, string? KrajIdentyfikatora, string Nazwa, AdresDto? Adres, string Kraj,
    string? Email, string? Telefon, bool Dostawca, bool Odbiorca, int? DomyslnyTerminPlatnosciDni, string? Notatki, bool Zarchiwizowany, DateTimeOffset UtworzonoO)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    /// <summary>Wartości aktywnych pól własnych tenanta (<c>null</c> — brak definicji); ustawiane przez handlery po odczycie z JSONB.</summary>
    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    internal static KontrahentDto Z(Kontrahent k) => new(
        k.Id.Value, k.Rodzaj.ToString(), k.RodzajIdentyfikatora.ToString(), k.Identyfikator, k.KrajIdentyfikatora, k.Nazwa, AdresDto.Z(k.Adres), k.Kraj,
        k.Email, k.Telefon, k.Dostawca, k.Odbiorca, k.DomyslnyTerminPlatnosciDni, k.Notatki, k.Zarchiwizowany, k.UtworzonoO);
}

public sealed record RachunekKontrahentaDto(Guid Id, string Numer, string NumerMaskowany, string Waluta, string StatusWeryfikacji, DateOnly? OstatniaWeryfikacja)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent-rachunek";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed record KontrahentSzczegolyDto(KontrahentDto Kontrahent, IReadOnlyList<RachunekKontrahentaDto> Rachunki)
{
    /// <summary>Ostrzeżenia z ostatnich sprawdzeń w rejestrach (ADR-095), w języku użytkownika.</summary>
    public IReadOnlyList<string> Ostrzezenia { get; init; } = [];
}

public sealed record KryteriaKontrahentow(
    string? Fraza, bool? Dostawca, bool? Odbiorca, string? Kraj, bool Zarchiwizowani, string Sortowanie, bool Malejaco,
    int Pominiecie, int Limit, CustomFieldQuery? PolaWlasne = null, CustomFieldSort? PolaSort = null);

public interface IKontrahentRepository
{
    void Add(Kontrahent kontrahent);

    Task<Kontrahent?> GetAsync(KontrahentId id, CancellationToken cancellationToken);

    /// <summary>Aktywny (niezarchiwizowany) kontrahent o danym NIP w bieżącym tenancie.</summary>
    Task<Kontrahent?> FindActiveByNipAsync(string nip, KontrahentId? except, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy, by wykryć kolejną stronę).</summary>
    Task<IReadOnlyList<Kontrahent>> SearchAsync(KryteriaKontrahentow kryteria, CancellationToken cancellationToken);
}

public interface IRachunekKontrahentaRepository
{
    void Add(RachunekKontrahenta rachunek);

    void Remove(RachunekKontrahenta rachunek);

    Task<IReadOnlyList<RachunekKontrahenta>> ListAsync(KontrahentId kontrahentId, CancellationToken cancellationToken);
}

/// <summary>Kontrakt publiczny dla dokumentów (05a): migawka danych kontrahenta na chwilę wystawienia.</summary>
public interface IKontrahenciQueries
{
    Task<KontrahentDto?> MigawkaAsync(Guid kontrahentId, CancellationToken cancellationToken);
}

internal static class KontrahenciSupport
{
    public const string PurposeNumer = "kontrahent-rachunek";
    public const string PurposeIndeks = "kontrahent-rachunek-numer";
    public static readonly Error NieIstnieje = Error.NotFound("kontrahent.nie_istnieje", "Kontrahent nie istnieje.");

    public static EncryptionContext Context(TenantId tenant, Guid id) => new(tenant, PurposeNumer, id.ToString());

    public static Error Duplikat(Kontrahent istniejacy) =>
        Error.Conflict("kontrahent.duplikat_nip", $"Aktywny kontrahent o tym NIP już istnieje (id: {istniejacy.Id.Value}).").WithArgs(("id", istniejacy.Id.Value));
}

// ---------- Zapytania ----------

[RequiresPermission("kontrahenci.odczyt")]
[AllowApiKey]
public sealed record SzukajKontrahentow(
    string? Fraza, string? Oznaczenie, string? Kraj, bool Zarchiwizowani, string? Sort, int? Limit, string? Kursor,
    IReadOnlyDictionary<string, string>? PolaWlasne = null)
    : IQuery<CursorPage<KontrahentDto>>, ITenantScoped;

public sealed class SzukajKontrahentowValidator : AbstractValidator<SzukajKontrahentow>
{
    public SzukajKontrahentowValidator()
    {
        // Ochrona przed kosztownymi zapytaniami: minimalna i maksymalna długość frazy.
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Oznaczenie).Must(o => o is "dostawca" or "odbiorca").When(x => x.Oznaczenie is not null)
            .WithMessage("Oznaczenie: dostawca lub odbiorca.");
        RuleFor(x => x.Kraj).Length(2).When(x => x.Kraj is not null);
    }
}

internal sealed class SzukajKontrahentowHandler(IKontrahentRepository kontrahenci, ICursorCodec cursors, ICustomFieldsService poleWlasne)
    : IRequestHandler<SzukajKontrahentow, Result<CursorPage<KontrahentDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["nazwa", "utworzono"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<KontrahentDto>>> Handle(SzukajKontrahentow request, CancellationToken cancellationToken)
    {
        var dozwolone = new HashSet<string>(Dozwolone, StringComparer.Ordinal);
        dozwolone.UnionWith(await poleWlasne.SortNamesAsync(KontrahentPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false));
        var sort = SortSpec.Parse(request.Sort, dozwolone, new SortField("nazwa", false));
        if (sort.IsFailure)
        {
            return sort.Error;
        }

        var pole = sort.Value.Fields[0];
        var page = new PageRequest(request.Limit, request.Kursor);
        // Kursor = podpisany (sort, przesunięcie); porządek (pole, id) jest stabilny, więc strony się nie powielają.
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        var filtry = await poleWlasne.ParseFiltersAsync(KontrahentPolaWlasne.EntityType, request.PolaWlasne, cancellationToken).ConfigureAwait(false);
        if (filtry.IsFailure)
        {
            return filtry.Error;
        }

        var kryteria = new KryteriaKontrahentow(
            request.Fraza?.Trim(), request.Oznaczenie == "dostawca" ? true : null, request.Oznaczenie == "odbiorca" ? true : null,
            request.Kraj?.ToUpperInvariant(), request.Zarchiwizowani, pole.Name, pole.Descending, przesuniecie, page.Limit,
            filtry.Value, await poleWlasne.ResolveSortAsync(KontrahentPolaWlasne.EntityType, pole.Name, cancellationToken).ConfigureAwait(false));
        var wiersze = await kontrahenci.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        var strona = wiersze.Take(page.Limit).ToList();
        string? next = null;
        if (wiersze.Count > page.Limit)
        {
            next = cursors.Encode($"{pole.Name}:{pole.Descending}|{przesuniecie + page.Limit}");
        }

        var dtos = new List<KontrahentDto>();
        foreach (var k in strona)
        {
            dtos.Add(KontrahentDto.Z(k) with { PolaWlasne = await poleWlasne.ReadAsync(KontrahentPolaWlasne.EntityType, k, k.Id.Value, false, cancellationToken).ConfigureAwait(false) });
        }

        return new CursorPage<KontrahentDto>(dtos, next);
    }
}

[RequiresPermission("kontrahenci.odczyt")]
[AllowApiKey]
public sealed record PobierzKontrahenta(Guid Id) : IQuery<KontrahentSzczegolyDto>, ITenantScoped;

internal sealed class PobierzKontrahentaHandler(IKontrahentRepository kontrahenci, IRachunekKontrahentaRepository rachunki, IFieldEncryptor encryptor, ICustomFieldsService poleWlasne, Weryfikacje.OstrzezeniaKontrahenta ostrzezenia)
    : IRequestHandler<PobierzKontrahenta, Result<KontrahentSzczegolyDto>>
{
    public async Task<Result<KontrahentSzczegolyDto>> Handle(PobierzKontrahenta request, CancellationToken cancellationToken)
    {
        var k = await kontrahenci.GetAsync(new KontrahentId(request.Id), cancellationToken).ConfigureAwait(false);
        if (k is null)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        var lista = new List<RachunekKontrahentaDto>();
        foreach (var r in await rachunki.ListAsync(k.Id, cancellationToken).ConfigureAwait(false))
        {
            var numer = await encryptor.DecryptAsync(r.NumerZaszyfrowany, KontrahenciSupport.Context(r.TenantId, r.Id.Value), cancellationToken).ConfigureAwait(false);
            lista.Add(new RachunekKontrahentaDto(r.Id.Value, numer, r.NumerMaskowany, r.Waluta, r.StatusWeryfikacji, r.OstatniaWeryfikacja));
        }

        var dto = KontrahentDto.Z(k) with { PolaWlasne = await poleWlasne.ReadAsync(KontrahentPolaWlasne.EntityType, k, k.Id.Value, true, cancellationToken).ConfigureAwait(false) };
        return new KontrahentSzczegolyDto(dto, lista) { Ostrzezenia = await ostrzezenia.KartyAsync(k, lista, cancellationToken).ConfigureAwait(false) };
    }
}

/// <summary>Historia zmian kontrahenta = wpisy dziennika audytu zasobu (przed/po z maskowaniem), bez wymagania uprawnień audytora.</summary>
[RequiresPermission("kontrahenci.odczyt")]
public sealed record HistoriaKontrahenta(Guid Id, int? Limit) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

internal sealed class HistoriaKontrahentaHandler(IKontrahentRepository kontrahenci, IAuditLog audit)
    : IRequestHandler<HistoriaKontrahenta, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(HistoriaKontrahenta request, CancellationToken cancellationToken)
    {
        if (await kontrahenci.GetAsync(new KontrahentId(request.Id), cancellationToken).ConfigureAwait(false) is null)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        var wpisy = await audit.QueryAsync(
            new AuditQuery(null, null, null, null, "kontrahent", request.Id.ToString(), null, Math.Clamp(request.Limit ?? 50, 1, 200)), cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<AuditEntryDto>>.Success(wpisy);
    }
}

// ---------- Komendy ----------

[RequiresPermission("kontrahenci.edycja")]
[AllowApiKey]
public sealed record UtworzKontrahenta(KontrahentDane Dane) : ICommand<KontrahentDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class KontrahentDaneValidator : AbstractValidator<KontrahentDane>
{
    public KontrahentDaneValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Kontrahent.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(254).When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Telefon).MaximumLength(32);
        RuleFor(x => x.Notatki).MaximumLength(2000);
    }
}

public sealed class UtworzKontrahentaValidator : AbstractValidator<UtworzKontrahenta>
{
    public UtworzKontrahentaValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new KontrahentDaneValidator());
}

internal sealed class UtworzKontrahentaHandler(IKontrahentRepository kontrahenci, ITenantContext tenant, IIdGenerator ids, TimeProvider time, ICustomFieldsService poleWlasne)
    : IRequestHandler<UtworzKontrahenta, Result<KontrahentDto>>
{
    public async Task<Result<KontrahentDto>> Handle(UtworzKontrahenta request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var dane = request.Dane.DoDomeny();
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var nowy = Kontrahent.Utworz(new KontrahentId(ids.NewId()), tenantId, dane.Value, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        if (nowy.Value.Nip is { } nip && await kontrahenci.FindActiveByNipAsync(nip, null, cancellationToken).ConfigureAwait(false) is { } istniejacy)
        {
            return KontrahenciSupport.Duplikat(istniejacy);
        }

        kontrahenci.Add(nowy.Value);
        var pola = await poleWlasne.ApplyAsync(KontrahentPolaWlasne.EntityType, nowy.Value, nowy.Value.Id.Value, request.Dane.PolaWlasne, true, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure
            ? pola.Error
            : KontrahentDto.Z(nowy.Value) with { PolaWlasne = await poleWlasne.ReadAsync(KontrahentPolaWlasne.EntityType, nowy.Value, nowy.Value.Id.Value, true, cancellationToken).ConfigureAwait(false) };
    }
}

[RequiresPermission("kontrahenci.edycja")]
[AllowApiKey]
public sealed record ZmienKontrahenta(Guid Id, KontrahentDane Dane) : ICommand<KontrahentDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienKontrahentaValidator : AbstractValidator<ZmienKontrahenta>
{
    public ZmienKontrahentaValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new KontrahentDaneValidator());
}

internal sealed class ZmienKontrahentaHandler(IKontrahentRepository kontrahenci, ICustomFieldsService poleWlasne) : IRequestHandler<ZmienKontrahenta, Result<KontrahentDto>>
{
    public async Task<Result<KontrahentDto>> Handle(ZmienKontrahenta request, CancellationToken cancellationToken)
    {
        var k = await kontrahenci.GetAsync(new KontrahentId(request.Id), cancellationToken).ConfigureAwait(false);
        if (k is null)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        var dane = request.Dane.DoDomeny();
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var wynik = k.Zmien(dane.Value);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (k.Nip is { } nip && await kontrahenci.FindActiveByNipAsync(nip, k.Id, cancellationToken).ConfigureAwait(false) is { } istniejacy)
        {
            return KontrahenciSupport.Duplikat(istniejacy);
        }

        var pola = await poleWlasne.ApplyAsync(KontrahentPolaWlasne.EntityType, k, k.Id.Value, request.Dane.PolaWlasne, false, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure
            ? pola.Error
            : KontrahentDto.Z(k) with { PolaWlasne = await poleWlasne.ReadAsync(KontrahentPolaWlasne.EntityType, k, k.Id.Value, true, cancellationToken).ConfigureAwait(false) };
    }
}

[RequiresPermission("kontrahenci.edycja")]
[AllowApiKey]
public sealed record ZarchiwizujKontrahenta(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZarchiwizujKontrahentaHandler(IKontrahentRepository kontrahenci) : IRequestHandler<ZarchiwizujKontrahenta, Result>
{
    public async Task<Result> Handle(ZarchiwizujKontrahenta request, CancellationToken cancellationToken) =>
        await kontrahenci.GetAsync(new KontrahentId(request.Id), cancellationToken).ConfigureAwait(false) is { } k
            ? k.Archiwizuj()
            : KontrahenciSupport.NieIstnieje;
}

[RequiresPermission("kontrahenci.edycja")]
[AllowApiKey]
public sealed record PrzywrocKontrahenta(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocKontrahentaHandler(IKontrahentRepository kontrahenci) : IRequestHandler<PrzywrocKontrahenta, Result>
{
    public async Task<Result> Handle(PrzywrocKontrahenta request, CancellationToken cancellationToken)
    {
        var k = await kontrahenci.GetAsync(new KontrahentId(request.Id), cancellationToken).ConfigureAwait(false);
        if (k is null)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        var wynik = k.Przywroc();
        if (wynik.IsFailure)
        {
            return wynik;
        }

        // Przywrócenie nie może złamać unikalności NIP wśród aktywnych.
        return k.Nip is { } nip && await kontrahenci.FindActiveByNipAsync(nip, k.Id, cancellationToken).ConfigureAwait(false) is { } istniejacy
            ? KontrahenciSupport.Duplikat(istniejacy)
            : Result.Success();
    }
}

[RequiresPermission("kontrahenci.edycja")]
[AllowApiKey]
public sealed record DodajRachunekKontrahenta(Guid KontrahentId, string Numer, string? Waluta)
    : ICommand<RachunekKontrahentaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent-rachunek";

    string Security.IAuditSubject.ResourceId => KontrahentId.ToString();
}

public sealed class DodajRachunekKontrahentaValidator : AbstractValidator<DodajRachunekKontrahenta>
{
    public DodajRachunekKontrahentaValidator() => RuleFor(x => x.Numer).NotEmpty().MaximumLength(40);
}

internal sealed class DodajRachunekKontrahentaHandler(
    IKontrahentRepository kontrahenci, IRachunekKontrahentaRepository rachunki, IFieldEncryptor encryptor, IBlindIndexer indexer, ITenantContext tenant, IIdGenerator ids,
    TimeProvider time) : IRequestHandler<DodajRachunekKontrahenta, Result<RachunekKontrahentaDto>>
{
    public async Task<Result<RachunekKontrahentaDto>> Handle(DodajRachunekKontrahenta request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var k = await kontrahenci.GetAsync(new KontrahentId(request.KontrahentId), cancellationToken).ConfigureAwait(false);
        if (k is null)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        // Numer: IBAN (PL i zagraniczne z poprawną sumą kontrolną); numery nie-IBAN dla zagranicy poza zakresem v1.
        var iban = Iban.Create(request.Numer);
        if (iban.IsFailure)
        {
            return iban.Error;
        }

        var waluta = Waluta.Create(request.Waluta ?? "PLN");
        if (waluta.IsFailure)
        {
            return waluta.Error;
        }

        var indeks = await indexer.ComputeAsync(iban.Value.Value, KontrahenciSupport.PurposeIndeks, tenantId, cancellationToken).ConfigureAwait(false);
        var istniejace = await rachunki.ListAsync(k.Id, cancellationToken).ConfigureAwait(false);
        if (istniejace.Any(r => r.NumerIndeks == indeks))
        {
            return Error.Conflict("kontrahent.rachunek_duplikat", "Ten rachunek jest już dodany.");
        }

        if (istniejace.Count >= RachunekKontrahenta.MaksymalnaLiczbaRachunkow)
        {
            return Error.BusinessRule("kontrahent.rachunki_limit", $"Najwyżej {RachunekKontrahenta.MaksymalnaLiczbaRachunkow} rachunków na kontrahenta.").WithArgs(("max", RachunekKontrahenta.MaksymalnaLiczbaRachunkow));
        }

        var id = new RachunekKontrahentaId(ids.NewId());
        var zaszyfrowany = await encryptor.EncryptAsync(iban.Value.Value, KontrahenciSupport.Context(tenantId, id.Value), cancellationToken).ConfigureAwait(false);
        var r = RachunekKontrahenta.Utworz(id, tenantId, k.Id, zaszyfrowany, indeks, iban.Value.Maskowany(), waluta.Value.Kod, time.GetUtcNow());
        rachunki.Add(r);
        return new RachunekKontrahentaDto(id.Value, iban.Value.Value, r.NumerMaskowany, r.Waluta, r.StatusWeryfikacji, r.OstatniaWeryfikacja);
    }
}

[RequiresPermission("kontrahenci.edycja")]
[AllowApiKey]
public sealed record UsunRachunekKontrahenta(Guid KontrahentId, Guid RachunekId) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent-rachunek";

    string Security.IAuditSubject.ResourceId => RachunekId.ToString();
}

internal sealed class UsunRachunekKontrahentaHandler(IKontrahentRepository kontrahenci, IRachunekKontrahentaRepository rachunki)
    : IRequestHandler<UsunRachunekKontrahenta, Result>
{
    public async Task<Result> Handle(UsunRachunekKontrahenta request, CancellationToken cancellationToken)
    {
        if (await kontrahenci.GetAsync(new KontrahentId(request.KontrahentId), cancellationToken).ConfigureAwait(false) is not { } k)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        var r = (await rachunki.ListAsync(k.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(x => x.Id.Value == request.RachunekId);
        if (r is null)
        {
            return Error.NotFound("kontrahent.rachunek_nie_istnieje", "Rachunek nie istnieje.");
        }

        r.OznaczUsuniety();
        rachunki.Remove(r);
        return Result.Success();
    }
}

// ---------- Akcje, uprawnienia, kontrakt publiczny ----------

internal sealed class KontrahentActionProvider : IActionProvider<KontrahentDto>
{
    public IEnumerable<ActionDefinition> GetActions(KontrahentDto k)
    {
        var baza = $"/api/v1/kontrahenci/{k.Id}";
        yield return new ActionDefinition(
            new ResourceAction("edytuj", "Edytuj", "PUT", baza), "kontrahenci.edycja", k.Zarchiwizowany ? "Kontrahent jest zarchiwizowany." : null);
        yield return k.Zarchiwizowany
            ? new ActionDefinition(new ResourceAction("przywroc", "Przywróć", "POST", $"{baza}/przywroc"), "kontrahenci.edycja")
            : new ActionDefinition(new ResourceAction("archiwizuj", "Archiwizuj", "POST", $"{baza}/archiwizuj"), "kontrahenci.edycja");
        yield return new ActionDefinition(
            new ResourceAction("dodaj-rachunek", "Dodaj rachunek", "POST", $"{baza}/rachunki"), "kontrahenci.edycja", k.Zarchiwizowany ? "Kontrahent jest zarchiwizowany." : null);
    }
}

internal sealed class KontrahenciPermissionProvider : IPermissionProvider
{
    public string Modul => "Kontrahenci";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kontrahenci", "odczyt", "Podgląd kontrahentów"),
        new("kontrahenci", "edycja", "Tworzenie i edycja kontrahentów"),
        new("kontrahenci", "weryfikuj", "Sprawdzanie kontrahentów w wykazie podatników VAT i VIES"),
    ];
}

internal sealed class KontrahenciQueries(IKontrahentRepository kontrahenci) : IKontrahenciQueries
{
    public async Task<KontrahentDto?> MigawkaAsync(Guid kontrahentId, CancellationToken cancellationToken) =>
        await kontrahenci.GetAsync(new KontrahentId(kontrahentId), cancellationToken).ConfigureAwait(false) is { } k ? KontrahentDto.Z(k) : null;
}

// ---------- Metadane UI ----------

[RequiresPermission("kontrahenci.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaKontrahenta(Guid? Id) : IQuery<KontrahentMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneFormularzaKontrahentaHandler(IKontrahentRepository kontrahenci, ICurrentPermissions permissions, Abstractions.Metadata.FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, UkladyUI.IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaKontrahenta, Result<KontrahentMetadaneFormularza>>
{
    public async Task<Result<KontrahentMetadaneFormularza>> Handle(MetadaneFormularzaKontrahenta request, CancellationToken cancellationToken)
    {
        KontrahentDto? zasob = null;
        if (request.Id is { } id)
        {
            if (await kontrahenci.GetAsync(new KontrahentId(id), cancellationToken).ConfigureAwait(false) is not { } k)
            {
                return KontrahenciSupport.NieIstnieje;
            }

            zasob = KontrahentDto.Z(k);
        }

        await poleWlasne.PreloadAsync(KontrahentPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            KontrahentUklady.Formularz, catalog.Fields(new Abstractions.Metadata.FormMetadataContext<KontrahentDto>(zasob, context)), cancellationToken).ConfigureAwait(false);
        return new KontrahentMetadaneFormularza(pola, uklad);
    }
}

[RequiresPermission("kontrahenci.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyKontrahentow : IQuery<Abstractions.Metadata.ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyKontrahentowHandler(ICurrentPermissions permissions, Abstractions.Metadata.FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, UkladyUI.IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyKontrahentow, Result<Abstractions.Metadata.ListMetadata>>
{
    public async Task<Result<Abstractions.Metadata.ListMetadata>> Handle(MetadaneListyKontrahentow request, CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(KontrahentPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            KontrahentUklady.Lista, catalog.List<KontrahentDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class KontrahenciNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("kontrahenci", "Kontrahenci", "/kontrahenci", "contacts", "kontrahenci.odczyt", 33, "Dane"),
    ];
}
