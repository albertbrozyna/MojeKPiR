using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Jpk;

internal sealed class JpkPermissionProvider : IPermissionProvider
{
    public string Modul => "Jpk";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("jpk", "odczyt", "Podgląd, walidacja i pobieranie wygenerowanych plików JPK"),
        new("jpk", "generuj", "Generowanie plików JPK"),
        new("jpk", "zatwierdz", "Zatwierdzanie plików JPK i oznaczanie ich jako wysłanych"),
    ];
}

/// <summary>Metadane pliku JPK (bez treści).</summary>
public sealed record PlikJpkDto(
    Guid Id, string Rodzaj, string KodSystemowy, byte CelZlozenia, DateOnly DataOd, DateOnly DataDo, int Rok, string Status, string Sha256, int RozmiarBajtow,
    int LiczbaWierszy, decimal SumaPrzychodow, IReadOnlyList<string> Ostrzezenia, DateTimeOffset WygenerowanoO, DateTimeOffset? ZatwierdzonoO,
    DateTimeOffset? WyslanoO, DateOnly? DataWyslania, string? NumerReferencyjny, DateTimeOffset? ZastapionoO)
{
    internal static PlikJpkDto Z(PlikJpk p) => new(
        p.Id.Value, p.Rodzaj, p.KodSystemowy, p.CelZlozenia, p.DataOd, p.DataDo, p.Rok, p.Status.ToString(), p.Sha256, p.RozmiarBajtow, p.LiczbaWierszy,
        p.SumaPrzychodow, p.Ostrzezenia, p.WygenerowanoO, p.ZatwierdzonoO, p.WyslanoO, p.DataWyslania, p.NumerReferencyjny, p.ZastapionoO);
}

/// <summary>Odpowiedź generowania: metadane zapisanego pliku i ostrzeżenia przetłumaczone na język użytkownika.</summary>
public sealed record WynikGenerowaniaJpkDto(PlikJpkDto Plik, IReadOnlyList<string> Ostrzezenia) : IAuditSubject
{
    string IAuditSubject.ResourceType => JpkSupport.TypZasobu;

    string IAuditSubject.ResourceId => Plik.Id.ToString();
}

/// <summary>Treść pliku do pobrania; pobranie jest komendą, więc trafia do audytu (eksport danych).</summary>
public sealed record TrescPlikuJpk(Guid Id, string Nazwa, string TypTresci, byte[] Tresc, string Sha256) : IAuditSubject
{
    string IAuditSubject.ResourceType => JpkSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed record WynikWalidacjiJpkDto(Guid Id, bool Poprawny, IReadOnlyList<BladSchematuJpk> Bledy, bool SkrotZgodny);

public static class JpkSupport
{
    public const string TypZasobu = "plik-jpk";

    public static readonly Error NieIstnieje = Error.NotFound("jpk.plik_nie_istnieje", "Plik JPK nie istnieje.");

    public static DateOnly Dzis(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    public static IJpkBlokadaOkresu? Blokada(IEnumerable<IJpkBlokadaOkresu> blokady, string rodzaj) => blokady.FirstOrDefault(b => b.Rodzaj == rodzaj);
}

// ---------- Zapytania ----------

[RequiresPermission("jpk.odczyt")]
public sealed record ListaPlikowJpk(string? Rodzaj, int? Rok) : IQuery<IReadOnlyList<PlikJpkDto>>, ITenantScoped;

public sealed class ListaPlikowJpkValidator : AbstractValidator<ListaPlikowJpk>
{
    public ListaPlikowJpkValidator()
    {
        RuleFor(x => x.Rodzaj).MaximumLength(16).Matches("^[A-Z0-9_]+$").When(x => x.Rodzaj is not null).WithErrorCode("jpk.rodzaj");
        RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null).WithErrorCode("kpir.okres");
    }
}

internal sealed class ListaPlikowJpkHandler(IPlikJpkRepository pliki) : IRequestHandler<ListaPlikowJpk, Result<IReadOnlyList<PlikJpkDto>>>
{
    public async Task<Result<IReadOnlyList<PlikJpkDto>>> Handle(ListaPlikowJpk request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PlikJpkDto>>.Success(await pliki.ListAsync(request.Rodzaj, request.Rok, cancellationToken).ConfigureAwait(false));
}

[RequiresPermission("jpk.odczyt")]
public sealed record PobierzPlikJpk(Guid Id) : IQuery<PlikJpkDto>, ITenantScoped;

internal sealed class PobierzPlikJpkHandler(IPlikJpkRepository pliki) : IRequestHandler<PobierzPlikJpk, Result<PlikJpkDto>>
{
    public async Task<Result<PlikJpkDto>> Handle(PobierzPlikJpk request, CancellationToken cancellationToken) =>
        await pliki.GetAsync(new PlikJpkId(request.Id), cancellationToken).ConfigureAwait(false) is { } plik ? PlikJpkDto.Z(plik) : JpkSupport.NieIstnieje;
}

/// <summary>Ponowna walidacja zapisanego pliku schematem i kontrola skrótu SHA-256 (integralność archiwum).</summary>
[RequiresPermission("jpk.odczyt")]
public sealed record WalidujPlikJpk(Guid Id) : IQuery<WynikWalidacjiJpkDto>, ITenantScoped;

internal sealed class WalidujPlikJpkHandler(IPlikJpkRepository pliki, IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator)
    : IRequestHandler<WalidujPlikJpk, Result<WynikWalidacjiJpkDto>>
{
    public async Task<Result<WynikWalidacjiJpkDto>> Handle(WalidujPlikJpk request, CancellationToken cancellationToken)
    {
        if (await pliki.GetAsync(new PlikJpkId(request.Id), cancellationToken).ConfigureAwait(false) is not { } plik)
        {
            return JpkSupport.NieIstnieje;
        }

        var generator = generatory.FirstOrDefault(g => g.Rodzaj == plik.Rodzaj);
        if (generator is null || !walidator.Obsluguje(generator.KodSchematu))
        {
            return Error.BusinessRule("jpk.rodzaj_nieobslugiwany", "Rodzaj JPK nie jest obsługiwany.").WithArgs(("rodzaj", plik.Rodzaj));
        }

        var bledy = walidator.Waliduj(generator.KodSchematu, plik.Tresc);
        return new WynikWalidacjiJpkDto(plik.Id.Value, bledy.Count == 0, bledy, PlikJpk.PoliczSha256(plik.Tresc) == plik.Sha256);
    }
}

// ---------- Komendy ----------

/// <summary>Pobranie pliku XML — komenda, bo eksport danych podatkowych jest audytowany.</summary>
[RequiresPermission("jpk.odczyt")]
public sealed record PobierzTrescPlikuJpk(Guid Id) : ICommand<TrescPlikuJpk>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => JpkSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PobierzTrescPlikuJpkHandler(IPlikJpkRepository pliki) : IRequestHandler<PobierzTrescPlikuJpk, Result<TrescPlikuJpk>>
{
    public async Task<Result<TrescPlikuJpk>> Handle(PobierzTrescPlikuJpk request, CancellationToken cancellationToken)
    {
        if (await pliki.GetAsync(new PlikJpkId(request.Id), cancellationToken).ConfigureAwait(false) is not { } plik)
        {
            return JpkSupport.NieIstnieje;
        }

        var nazwa = $"JPK_{plik.Rodzaj}_{plik.DataOd:yyyyMMdd}_{plik.DataDo:yyyyMMdd}_{plik.Id.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture)[..8]}.xml";
        return new TrescPlikuJpk(plik.Id.Value, nazwa, "application/xml", System.Text.Encoding.UTF8.GetBytes(plik.Tresc), plik.Sha256);
    }
}

[RequiresPermission("jpk.zatwierdz")]
public sealed record ZatwierdzPlikJpk(Guid Id) : ICommand<PlikJpkDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => JpkSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZatwierdzPlikJpkHandler(IPlikJpkRepository pliki, IEnumerable<IJpkBlokadaOkresu> blokady, TimeProvider time)
    : IRequestHandler<ZatwierdzPlikJpk, Result<PlikJpkDto>>
{
    public async Task<Result<PlikJpkDto>> Handle(ZatwierdzPlikJpk request, CancellationToken cancellationToken)
    {
        if (await pliki.GetAsync(new PlikJpkId(request.Id), cancellationToken).ConfigureAwait(false) is not { } plik)
        {
            return JpkSupport.NieIstnieje;
        }

        if (JpkSupport.Blokada(blokady, plik.Rodzaj) is { } blokada)
        {
            var kontrola = await blokada.SprawdzAsync(plik, cancellationToken).ConfigureAwait(false);
            if (kontrola.IsFailure)
            {
                return kontrola.Error;
            }
        }

        var wynik = plik.Zatwierdz(time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : PlikJpkDto.Z(plik);
    }
}

/// <summary>
/// Ręczne oznaczenie pliku jako wysłanego (tryb awaryjny wobec bramki MF, etap 07d): numer referencyjny z systemu MF wpisuje użytkownik.
/// Po oznaczeniu moduł źródłowy blokuje okres, którego dotyczy plik (dla PKPIR — miesiące księgi).
/// </summary>
[RequiresPermission("jpk.zatwierdz")]
public sealed record OznaczPlikJpkJakoWyslany(Guid Id, string? NumerReferencyjny, DateOnly DataWyslania) : ICommand<PlikJpkDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => JpkSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class OznaczPlikJpkJakoWyslanyValidator : AbstractValidator<OznaczPlikJpkJakoWyslany>
{
    public OznaczPlikJpkJakoWyslanyValidator() =>
        RuleFor(x => x.NumerReferencyjny).NotEmpty().MaximumLength(PlikJpk.MaksymalnaDlugoscNumeruReferencyjnego).WithErrorCode("jpk.numer_referencyjny");
}

internal sealed class OznaczPlikJpkJakoWyslanyHandler(IPlikJpkRepository pliki, IEnumerable<IJpkBlokadaOkresu> blokady, TimeProvider time)
    : IRequestHandler<OznaczPlikJpkJakoWyslany, Result<PlikJpkDto>>
{
    public async Task<Result<PlikJpkDto>> Handle(OznaczPlikJpkJakoWyslany request, CancellationToken cancellationToken)
    {
        if (await pliki.GetAsync(new PlikJpkId(request.Id), cancellationToken).ConfigureAwait(false) is not { } plik)
        {
            return JpkSupport.NieIstnieje;
        }

        var blokada = JpkSupport.Blokada(blokady, plik.Rodzaj);
        if (blokada is not null)
        {
            var kontrola = await blokada.SprawdzAsync(plik, cancellationToken).ConfigureAwait(false);
            if (kontrola.IsFailure)
            {
                return kontrola.Error;
            }
        }

        var wynik = plik.OznaczJakoWyslany(request.NumerReferencyjny, request.DataWyslania, JpkSupport.Dzis(time), time.GetUtcNow());
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (blokada is not null)
        {
            var blokowanie = await blokada.ZablokujAsync(plik, cancellationToken).ConfigureAwait(false);
            if (blokowanie.IsFailure)
            {
                return blokowanie.Error;
            }
        }

        return PlikJpkDto.Z(plik);
    }
}
