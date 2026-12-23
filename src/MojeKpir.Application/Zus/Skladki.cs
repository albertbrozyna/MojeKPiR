using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Zus;

public sealed record WersjaSkladekZusDto(int Wersja, DateTimeOffset ZatwierdzonoO, decimal Razem, string? Uzasadnienie);

/// <summary>
/// Składki miesiąca liczone na bieżąco; <see cref="Status"/>: <c>Robocze</c>, <c>Zatwierdzone</c> albo <c>WymagaKorekty</c> (po zatwierdzeniu zmienił się dochód, ulga
/// lub ustawienie). <see cref="PodstawaObliczenZdrowotnej"/> to dochód poprzedniego miesiąca albo przychód od początku roku (ryczałt).
/// </summary>
public sealed record SkladkiZusDto(
    string Miesiac, string Status, int Wersja, string Wariant, string FormaOpodatkowania, int DniUbezpieczenia, decimal PodstawaSpoleczna, decimal Emerytalna, decimal Rentowa,
    decimal Chorobowa, decimal Wypadkowa, decimal SpoleczneRazem, decimal FunduszPracy, decimal FunduszSolidarnosciowy, decimal PodstawaObliczenZdrowotnej, decimal PodstawaZdrowotna,
    decimal Zdrowotna, decimal Razem, DateOnly Termin, decimal Zaplacono, decimal DoZaplaty, string? Uzasadnienie, IReadOnlyList<string> Ostrzezenia,
    IReadOnlyList<WersjaSkladekZusDto> Wersje);

public static class StatusySkladekZus
{
    public const string Robocze = "Robocze";
    public const string Zatwierdzone = "Zatwierdzone";
    public const string WymagaKorekty = "WymagaKorekty";

    public static readonly IReadOnlyList<string> Wszystkie = [Robocze, Zatwierdzone, WymagaKorekty];
}

internal static class ZusSupport
{
    public const string TypSkladek = "zus-skladki";
    public const string TypUstawien = "zus-ustawienia";
    public const string TypPlatnosci = "zus-platnosc";
    public const string WzorzecMiesiaca = @"^\d{4}-(0[1-9]|1[0-2])$";

    public static DateOnly? Parsuj(string? kod) =>
        DateOnly.TryParseExact(kod, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 2000 and <= 2200 ? d : null;

    public static string Kod(DateOnly miesiac) => miesiac.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static Error BledneOkres => Error.Validation("zus.miesiac", "Miesiąc w postaci RRRR-MM.");

    public static SkladkiZusDto Dto(LiczenieZus.Stan stan, LiczenieZus.Miesiac m)
    {
        var wersje = stan.Skladki.Where(s => s.Miesiac == m.Poczatek).OrderBy(s => s.Wersja).ToList();
        var ostatnia = wersje.LastOrDefault();
        var status = ostatnia is null ? StatusySkladekZus.Robocze : ostatnia.Kwoty == m.Kwoty ? StatusySkladekZus.Zatwierdzone : StatusySkladekZus.WymagaKorekty;
        var k = m.Kwoty;
        var s = k.Spoleczne;
        var zaplacono = stan.Platnosci.Where(p => p.Rodzaj == RodzajPlatnosciZus.Skladki && p.Miesiac == m.Poczatek).Sum(p => p.Kwota);
        return new SkladkiZusDto(
            Kod(m.Poczatek), status, ostatnia?.Wersja ?? 0, k.Wariant, k.FormaOpodatkowania, k.DniUbezpieczenia, s.Podstawa, s.Emerytalna, s.Rentowa, s.Chorobowa, s.Wypadkowa, s.Razem,
            s.FunduszPracy, s.FunduszSolidarnosciowy, k.PodstawaObliczenZdrowotnej, k.PodstawaZdrowotna, k.Zdrowotna, k.Razem, m.Termin, zaplacono, k.Razem - zaplacono, null, m.Ostrzezenia,
            [.. wersje.Select(w => new WersjaSkladekZusDto(w.Wersja, w.ZatwierdzonoO, w.Razem, w.Uzasadnienie))]);
    }
}

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record SkladkiZusRoku(int? Rok) : IQuery<CursorPage<SkladkiZusDto>>, ITenantScoped;

public sealed class SkladkiZusRokuValidator : AbstractValidator<SkladkiZusRoku>
{
    public SkladkiZusRokuValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class SkladkiZusRokuHandler(LiczenieZus liczenie, IBusinessCalendar kalendarz) : IRequestHandler<SkladkiZusRoku, Result<CursorPage<SkladkiZusDto>>>
{
    public async Task<Result<CursorPage<SkladkiZusDto>>> Handle(SkladkiZusRoku request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var stan = await liczenie.StanAsync(cancellationToken).ConfigureAwait(false);
        var wynik = new List<SkladkiZusDto>();
        if (LiczenieZus.PierwszyMiesiac(stan) is { } pierwszy)
        {
            for (var m = new DateOnly(rok, 1, 1); m.Year == rok && m <= dzis; m = m.AddMonths(1))
            {
                if (m < pierwszy)
                {
                    continue;
                }

                var r = await liczenie.MiesiacAsync(m, cancellationToken).ConfigureAwait(false);
                if (r.IsFailure)
                {
                    return r.Error;
                }

                wynik.Add(ZusSupport.Dto(stan, r.Value));
            }
        }

        wynik.Reverse();
        return new CursorPage<SkladkiZusDto>(wynik, null);
    }
}

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record PobierzSkladkiZus(string Miesiac) : IQuery<SkladkiZusDto>, ITenantScoped;

internal sealed class PobierzSkladkiZusHandler(LiczenieZus liczenie) : IRequestHandler<PobierzSkladkiZus, Result<SkladkiZusDto>>
{
    public async Task<Result<SkladkiZusDto>> Handle(PobierzSkladkiZus request, CancellationToken cancellationToken)
    {
        if (ZusSupport.Parsuj(request.Miesiac) is not { } miesiac)
        {
            return ZusSupport.BledneOkres;
        }

        var r = await liczenie.MiesiacAsync(miesiac, cancellationToken).ConfigureAwait(false);
        return r.IsFailure ? r.Error : ZusSupport.Dto(await liczenie.StanAsync(cancellationToken).ConfigureAwait(false), r.Value);
    }
}

/// <summary><paramref name="Razem"/> — kwota widziana przez użytkownika; inna przy zatwierdzaniu oznacza, że dane zmieniły się w międzyczasie.</summary>
public sealed record ZatwierdzenieSkladekZusDane(string? Uzasadnienie, decimal? Razem = null);

/// <summary>Zatwierdza składki miesiąca albo ich korektę (kolejną wersję).</summary>
[RequiresPermission("zus.zatwierdz")]
[AllowApiKey]
public sealed record ZatwierdzSkladkiZus(string Miesiac, ZatwierdzenieSkladekZusDane Dane) : ICommand<SkladkiZusDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => ZusSupport.TypSkladek;

    string IAuditSubject.ResourceId => Miesiac;
}

public sealed class ZatwierdzSkladkiZusValidator : AbstractValidator<ZatwierdzSkladkiZus>
{
    public ZatwierdzSkladkiZusValidator()
    {
        RuleFor(x => x.Miesiac).Matches(ZusSupport.WzorzecMiesiaca).WithMessage("Miesiąc w postaci RRRR-MM.");
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Uzasadnienie).MaximumLength(SkladkiZus.MaksymalnaDlugoscUzasadnienia).When(x => x.Dane is not null).OverridePropertyName("uzasadnienie");
    }
}

internal sealed class ZatwierdzSkladkiZusHandler(
    IZusRepository zus, LiczenieZus liczenie, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZatwierdzSkladkiZus, Result<SkladkiZusDto>>
{
    public async Task<Result<SkladkiZusDto>> Handle(ZatwierdzSkladkiZus request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (ZusSupport.Parsuj(request.Miesiac) is not { } miesiac)
        {
            return ZusSupport.BledneOkres;
        }

        if (miesiac.AddMonths(1) > kalendarz.Today())
        {
            return Error.BusinessRule("zus.miesiac_trwa", "Miesiąc jeszcze się nie skończył.");
        }

        var r = await liczenie.MiesiacAsync(miesiac, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        if (r.Value.Ostrzezenia.Contains(LiczenieZus.FunduszeNieogloszone))
        {
            return Error.BusinessRule("zus.brak_stop_funduszy", "Nie ogłoszono jeszcze stóp Funduszu Pracy i Funduszu Solidarnościowego na ten rok.");
        }

        if (request.Dane.Razem is { } widziane && widziane != r.Value.Kwoty.Razem)
        {
            return Error.Conflict("zus.skladki_zmienione", "Składki zmieniły się w międzyczasie — sprawdź je jeszcze raz.");
        }

        var stan = await liczenie.StanAsync(cancellationToken).ConfigureAwait(false);
        var s = SkladkiZus.Zatwierdz(
            new SkladkiZusId(ids.NewId()), tenantId, miesiac, stan.Skladki.LastOrDefault(x => x.Miesiac == miesiac), r.Value.Kwoty, request.Dane.Uzasadnienie, time.GetUtcNow());
        if (s.IsFailure)
        {
            return s.Error;
        }

        zus.Add(s.Value);
        return ZusSupport.Dto(stan with { Skladki = [.. stan.Skladki, s.Value] }, r.Value);
    }
}

/// <summary>Roczne rozliczenie składki zdrowotnej; <see cref="Ostrzezenia"/> z kodem <c>rok_w_toku</c> oznaczają prognozę.</summary>
public sealed record RozliczenieRoczneZdrowotnejDto(
    int Rok, string FormaOpodatkowania, int Miesiace, decimal PodstawaObliczen, decimal PodstawaRoczna, decimal SkladkaRoczna, decimal SumaNaleznych, decimal SumaZaplaconych,
    decimal Doplata, decimal Zwrot, DateOnly Termin, IReadOnlyList<string> Ostrzezenia);

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record RozliczenieRoczneZdrowotnej(int? Rok) : IQuery<RozliczenieRoczneZdrowotnejDto>, ITenantScoped;

public sealed class RozliczenieRoczneZdrowotnejValidator : AbstractValidator<RozliczenieRoczneZdrowotnej>
{
    public RozliczenieRoczneZdrowotnejValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class RozliczenieRoczneZdrowotnejHandler(LiczenieZus liczenie, IBusinessCalendar kalendarz)
    : IRequestHandler<RozliczenieRoczneZdrowotnej, Result<RozliczenieRoczneZdrowotnejDto>>
{
    public async Task<Result<RozliczenieRoczneZdrowotnejDto>> Handle(RozliczenieRoczneZdrowotnej request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var r = await liczenie.RokAsync(rok, dzis, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        // Dopłata wynika ze składek należnych, zwrot — z faktycznie wpłaconych (art. 81 ust. 2i i 2j).
        var w = r.Value;
        return new RozliczenieRoczneZdrowotnejDto(
            rok, w.Forma, w.Miesiace, w.Podstawa, w.Skladka.Podstawa, w.Skladka.Skladka, w.Nalezne, w.Zaplacone, Math.Max(w.Skladka.Skladka - w.Nalezne, 0m),
            Math.Max(w.Zaplacone - w.Skladka.Skladka, 0m), w.Termin, w.Ostrzezenia);
    }
}
