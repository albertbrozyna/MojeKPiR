using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary><see cref="Waga"/> to udział powodu w pewności po ustawieniach firmy; w zapisanym dopasowaniu <c>null</c>, bo wagi mogły się od tego czasu zmienić.</summary>
public sealed record UzasadnienieDto(string Kod, string Opis, decimal? Waga, string? Wartosc);

public sealed record RozrachunekPropozycjiDto(Guid Id, string Numer, string? KontrahentNazwa, DateOnly? Termin, decimal Saldo, decimal Kwota);

public sealed record PropozycjaDopasowaniaDto(
    string Klucz, string Cel, string CelNazwa, decimal Pewnosc, bool Pewna, IReadOnlyList<UzasadnienieDto> Uzasadnienia, IReadOnlyList<RozrachunekPropozycjiDto> Rozrachunki, string? Okres, Guid? ZapisId);

public sealed record DopasowanieDto(
    Guid Id, string Cel, string CelNazwa, Guid? ZapisId, bool ZapisUtworzony, string? Okres, string Sposob, decimal? Pewnosc, IReadOnlyList<UzasadnienieDto> Uzasadnienia, DateTimeOffset UtworzonoO);

public sealed record TransakcjaParowaniaDto(TransakcjaBankowaDto Transakcja, DopasowanieDto? Dopasowanie) : IAuditSubject
{
    string IAuditSubject.ResourceType => ParowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Transakcja.Id.ToString();
}

internal static class ParowanieSupport
{
    public const string TypZasobu = "transakcja-bankowa";
    public const string Uprawnienie = "wyciagi.dopasuj";

    public static readonly Error TransakcjaNieIstnieje = Error.NotFound("wyciagi.transakcja_nie_istnieje", "Transakcja bankowa nie istnieje.");

    public static readonly Error PropozycjaNieaktualna = Error.Conflict("wyciagi.propozycja_nieaktualna", "Ta propozycja jest już nieaktualna — wczytaj propozycje ponownie.");

    /// <summary>Uprawnienia użytkownika; brak członkostwa to brak praw, nigdy tryb programu.</summary>
    public static async Task<EffectivePermissions> PrawaAsync(ICurrentPermissions uprawnienia, CancellationToken ct) =>
        await uprawnienia.GetAsync(ct).ConfigureAwait(false) ?? new EffectivePermissions(new HashSet<string>(), []);

    public static string CelNazwa(ITranslator translator, string cel) => translator.T($"wyciagi.cel.{cel}");

    public static string Powod(ITranslator translator, string kod) => translator.T($"wyciagi.powod_dopasowania.{kod}");

    public static TransakcjaParowaniaDto Dto(TransakcjaBankowa t, DopasowanieTransakcji? d, ITranslator translator) => new(
        TransakcjaBankowaDto.Z(t),
        d is null ? null : new DopasowanieDto(
            d.Id.Value, d.Cel, CelNazwa(translator, d.Cel), d.ZapisId, d.ZapisUtworzony, d.Okres, d.Sposob.ToString(), d.Pewnosc,
            [.. d.Uzasadnienia.Select(u => new UzasadnienieDto(u.Kod, Powod(translator, u.Kod), null, u.Wartosc))], d.UtworzonoO));
}

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record PobierzTransakcjeBankowa(Guid Id) : IQuery<TransakcjaParowaniaDto>, ITenantScoped;

internal sealed class PobierzTransakcjeBankowaHandler(IParowanieRepository parowanie, ITranslator translator) : IRequestHandler<PobierzTransakcjeBankowa, Result<TransakcjaParowaniaDto>>
{
    public async Task<Result<TransakcjaParowaniaDto>> Handle(PobierzTransakcjeBankowa request, CancellationToken cancellationToken) =>
        await parowanie.TransakcjaAsync(new TransakcjaBankowaId(request.Id), cancellationToken).ConfigureAwait(false) is { } t
            ? ParowanieSupport.Dto(t, await parowanie.DopasowanieAsync(t.Id, cancellationToken).ConfigureAwait(false), translator)
            : ParowanieSupport.TransakcjaNieIstnieje;
}

/// <summary>Z czym program powiązałby transakcję i dlaczego, od najpewniejszej propozycji.</summary>
[RequiresPermission(ParowanieSupport.Uprawnienie)]
[AllowApiKey]
public sealed record PropozycjeDopasowania(Guid Id) : IQuery<IReadOnlyList<PropozycjaDopasowaniaDto>>, ITenantScoped;

internal sealed class PropozycjeDopasowaniaHandler(IParowanieRepository parowanie, SilnikParowania silnik, ICurrentPermissions uprawnienia, ITranslator translator)
    : IRequestHandler<PropozycjeDopasowania, Result<IReadOnlyList<PropozycjaDopasowaniaDto>>>
{
    public async Task<Result<IReadOnlyList<PropozycjaDopasowaniaDto>>> Handle(PropozycjeDopasowania request, CancellationToken cancellationToken)
    {
        if (await parowanie.TransakcjaAsync(new TransakcjaBankowaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return ParowanieSupport.TransakcjaNieIstnieje;
        }

        if (t.Stan == StanTransakcji.Dopasowana)
        {
            return Result<IReadOnlyList<PropozycjaDopasowaniaDto>>.Success([]);
        }

        var wagi = (await silnik.UstawieniaAsync(cancellationToken).ConfigureAwait(false)).Wagi;
        var propozycje = await silnik.ProponujAsync(t, await ParowanieSupport.PrawaAsync(uprawnienia, cancellationToken).ConfigureAwait(false), tylkoAutomatyczne: false, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<PropozycjaDopasowaniaDto>>.Success([.. propozycje.Select(p => Dto(p, wagi))]);
    }

    private PropozycjaDopasowaniaDto Dto(OcenionaPropozycja p, IReadOnlyDictionary<string, decimal> wagi)
    {
        var d = p.Propozycja.Dane;
        return new PropozycjaDopasowaniaDto(
            p.Klucz, d.Cel, ParowanieSupport.CelNazwa(translator, d.Cel), p.Pewnosc, p.Pewna,
            [.. p.Propozycja.Uzasadnienia.Select(u => new UzasadnienieDto(u.Kod, ParowanieSupport.Powod(translator, u.Kod), wagi.GetValueOrDefault(u.Kod) * u.Sila, u.Wartosc))],
            [
                .. p.Propozycja.Rozrachunki.Select(r => new RozrachunekPropozycjiDto(
                    r.Id.Value, r.Numer, r.KontrahentNazwa, r.Termin, r.Saldo, d.Alokacje?.FirstOrDefault(a => a.RozrachunekId == r.Id.Value)?.Kwota ?? 0m)),
            ],
            d.Okres, d.ZapisId);
    }
}

/// <summary>Przyjmuje propozycję o podanym kluczu. Propozycje są liczone od nowa; jeśli ta się zmieniła (np. faktura jest już zapłacona), odpowiedzią jest konflikt.</summary>
[RequiresPermission(ParowanieSupport.Uprawnienie)]
[AllowApiKey]
public sealed record ZaakceptujDopasowanie(Guid Id, string? Klucz) : ICommand<TransakcjaParowaniaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ParowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZaakceptujDopasowanieValidator : AbstractValidator<ZaakceptujDopasowanie>
{
    public ZaakceptujDopasowanieValidator() => RuleFor(x => x.Klucz).NotEmpty().MaximumLength(64);
}

/// <summary>Dopasowanie wskazane przez użytkownika: rozrachunki z kwotami, istniejąca płatność albo wpłata do ZUS czy na podatek.</summary>
[RequiresPermission(ParowanieSupport.Uprawnienie)]
[AllowApiKey]
public sealed record DopasujRecznie(Guid Id, DopasowanieDane Dane) : ICommand<TransakcjaParowaniaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ParowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class DopasujRecznieValidator : AbstractValidator<DopasujRecznie>
{
    private const int MaksymalnieAlokacji = 100;

    public DopasujRecznieValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Cel).NotEmpty().MaximumLength(DopasowanieTransakcji.MaksymalnaDlugoscCelu).OverridePropertyName("cel");
            RuleFor(x => x.Dane.Okres).MaximumLength(DopasowanieTransakcji.MaksymalnaDlugoscOkresu).OverridePropertyName("okres");
            RuleFor(x => x.Dane.Opis).MaximumLength(Platnosc.MaksymalnaDlugoscOpisu).OverridePropertyName("opis");
            RuleFor(x => x.Dane.KontrahentNazwa).MaximumLength(Rozrachunek.MaksymalnaDlugoscNazwy).OverridePropertyName("kontrahentNazwa");
            RuleFor(x => x.Dane.Alokacje!.Count).LessThanOrEqualTo(MaksymalnieAlokacji).When(x => x.Dane.Alokacje is not null).OverridePropertyName("alokacje");
            RuleFor(x => x.Dane.Alokacje!).Must(a => a.Select(x => x.RozrachunekId).Distinct().Count() == a.Count).When(x => x.Dane.Alokacje is not null).OverridePropertyName("alokacje")
                .WithMessage("Każdy rozrachunek może wystąpić raz.");
        });
    }
}

[RequiresPermission(ParowanieSupport.Uprawnienie)]
[AllowApiKey]
public sealed record ZignorujTransakcje(Guid Id, string? Powod) : ICommand<TransakcjaParowaniaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ParowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Cofa dopasowanie razem z płatnością, która z niego powstała, albo przywraca pominiętą transakcję.</summary>
[RequiresPermission(ParowanieSupport.Uprawnienie)]
public sealed record CofnijDopasowanie(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ParowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ParowanieTransakcjiHandler(IParowanieRepository parowanie, SilnikParowania silnik, ICurrentPermissions uprawnienia, ITranslator translator)
    : IRequestHandler<ZaakceptujDopasowanie, Result<TransakcjaParowaniaDto>>, IRequestHandler<DopasujRecznie, Result<TransakcjaParowaniaDto>>,
        IRequestHandler<ZignorujTransakcje, Result<TransakcjaParowaniaDto>>, IRequestHandler<CofnijDopasowanie, Result>
{
    public async Task<Result<TransakcjaParowaniaDto>> Handle(ZaakceptujDopasowanie request, CancellationToken cancellationToken)
    {
        if (await parowanie.TransakcjaDoZmianyAsync(new TransakcjaBankowaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return ParowanieSupport.TransakcjaNieIstnieje;
        }

        if (t.Stan == StanTransakcji.Dopasowana)
        {
            return BledyParowania.JuzDopasowana;
        }

        var prawa = await ParowanieSupport.PrawaAsync(uprawnienia, cancellationToken).ConfigureAwait(false);
        var propozycja = (await silnik.ProponujAsync(t, prawa, tylkoAutomatyczne: false, cancellationToken).ConfigureAwait(false)).FirstOrDefault(p => p.Klucz == request.Klucz);
        if (propozycja is null)
        {
            return ParowanieSupport.PropozycjaNieaktualna;
        }

        var wynik = await silnik.ZapiszAsync(t, propozycja.Propozycja.Dane, SposobDopasowania.Propozycja, propozycja, prawa, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : ParowanieSupport.Dto(t, wynik.Value, translator);
    }

    public async Task<Result<TransakcjaParowaniaDto>> Handle(DopasujRecznie request, CancellationToken cancellationToken)
    {
        if (await parowanie.TransakcjaDoZmianyAsync(new TransakcjaBankowaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return ParowanieSupport.TransakcjaNieIstnieje;
        }

        var prawa = await ParowanieSupport.PrawaAsync(uprawnienia, cancellationToken).ConfigureAwait(false);
        var wynik = await silnik.ZapiszAsync(t, request.Dane, SposobDopasowania.Reczne, null, prawa, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : ParowanieSupport.Dto(t, wynik.Value, translator);
    }

    public async Task<Result<TransakcjaParowaniaDto>> Handle(ZignorujTransakcje request, CancellationToken cancellationToken)
    {
        if (await parowanie.TransakcjaDoZmianyAsync(new TransakcjaBankowaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return ParowanieSupport.TransakcjaNieIstnieje;
        }

        var wynik = t.Pomin(request.Powod ?? string.Empty);
        return wynik.IsFailure ? wynik.Error : ParowanieSupport.Dto(t, null, translator);
    }

    public async Task<Result> Handle(CofnijDopasowanie request, CancellationToken cancellationToken) =>
        await parowanie.TransakcjaDoZmianyAsync(new TransakcjaBankowaId(request.Id), cancellationToken).ConfigureAwait(false) is { } t
            ? await silnik.CofnijAsync(
                t, translator.T("wyciagi.powod_cofniecia"), await ParowanieSupport.PrawaAsync(uprawnienia, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false)
            : ParowanieSupport.TransakcjaNieIstnieje;
}

public sealed record WynikParowaniaDto(int Sprawdzono, int Dopasowano);

/// <summary>Przyjmuje naraz wszystkie jednoznaczne propozycje (najwyżej <see cref="MaksymalnieNaraz"/> najstarszych transakcji), np. po większym imporcie.</summary>
[RequiresPermission(ParowanieSupport.Uprawnienie)]
[AllowApiKey]
public sealed record DopasujJednoznaczne(Guid? ImportId) : ICommand<WynikParowaniaDto>, ITenantScoped, IAuditSubject
{
    public const int MaksymalnieNaraz = 500;

    string IAuditSubject.ResourceType => "import-wyciagu";

    string IAuditSubject.ResourceId => ImportId?.ToString() ?? "*";
}

internal sealed class DopasujJednoznaczneHandler(IParowanieRepository parowanie, IImportWyciaguRepository importy, SilnikParowania silnik, ICurrentPermissions uprawnienia)
    : IRequestHandler<DopasujJednoznaczne, Result<WynikParowaniaDto>>
{
    public async Task<Result<WynikParowaniaDto>> Handle(DopasujJednoznaczne request, CancellationToken cancellationToken)
    {
        if (request.ImportId is { } id && await importy.GetAsync(new ImportWyciaguId(id), cancellationToken).ConfigureAwait(false) is null)
        {
            return WyciagiSupport.ImportNieIstnieje;
        }

        var prawa = await ParowanieSupport.PrawaAsync(uprawnienia, cancellationToken).ConfigureAwait(false);
        var nowe = await parowanie.NoweAsync(request.ImportId is { } i ? new ImportWyciaguId(i) : null, DopasujJednoznaczne.MaksymalnieNaraz, cancellationToken).ConfigureAwait(false);
        var dopasowano = 0;
        foreach (var t in nowe)
        {
            if (await silnik.JednoznacznaAsync(t, prawa, cancellationToken).ConfigureAwait(false) is { } p)
            {
                var wynik = await silnik.ZapiszAsync(t, p.Propozycja.Dane, SposobDopasowania.Propozycja, p, prawa, cancellationToken).ConfigureAwait(false);
                if (wynik.IsFailure)
                {
                    return wynik.Error;
                }

                dopasowano++;
            }
        }

        return new WynikParowaniaDto(nowe.Count, dopasowano);
    }
}

/// <summary>Auto-akceptacja po imporcie — tylko gdy firma ją włączyła. Działa program, nie użytkownik, i tak jest zapisana w audycie.</summary>
internal sealed class AutomatyczneParowanieHandler(ITenantContext tenant, IParowanieRepository parowanie, SilnikParowania silnik, IAuditLog audit) : IEventHandler<ImportWyciaguZatwierdzony>
{
    public async Task Handle(ImportWyciaguZatwierdzony domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (!(await silnik.UstawieniaAsync(cancellationToken).ConfigureAwait(false)).AutoAkceptacja)
        {
            return;
        }

        foreach (var t in await parowanie.NoweAsync(new ImportWyciaguId(domainEvent.ImportId), int.MaxValue, cancellationToken).ConfigureAwait(false))
        {
            if (await silnik.JednoznacznaAsync(t, null, cancellationToken).ConfigureAwait(false) is not { } p)
            {
                continue;
            }

            var wynik = await silnik.ZapiszAsync(t, p.Propozycja.Dane, SposobDopasowania.Automatyczne, p, null, cancellationToken).ConfigureAwait(false);
            if (wynik.IsFailure)
            {
                throw new InvalidOperationException($"Nie można automatycznie dopasować transakcji: {wynik.Error.Code}.");
            }

            await audit.AppendAsync(
                new AuditRecord(AuditActorType.System, null, "AutomatyczneDopasowanie", ParowanieSupport.TypZasobu, t.Id.Value.ToString(), AuditOutcome.Success, null, null, null),
                cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>Płatność anulowana poza wyciągami: jej transakcja znowu czeka na parowanie.</summary>
internal sealed class AnulowanaPlatnoscTransakcjiHandler(ITenantContext tenant, IParowanieRepository parowanie, TimeProvider time) : IEventHandler<PlatnoscAnulowana>
{
    public async Task Handle(PlatnoscAnulowana domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await parowanie.DopasowanieZapisuAsync(domainEvent.PlatnoscId, cancellationToken).ConfigureAwait(false) is not { } d)
        {
            return;
        }

        d.Cofnij(null, time.GetUtcNow());
        if (await parowanie.TransakcjaDoZmianyAsync(d.TransakcjaId, cancellationToken).ConfigureAwait(false) is { Stan: StanTransakcji.Dopasowana } t)
        {
            _ = t.Zwolnij();
        }
    }
}
