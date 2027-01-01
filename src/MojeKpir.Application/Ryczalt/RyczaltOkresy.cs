using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

public sealed record PozycjaRyczaltuDto(decimal Stopa, decimal Przychod, decimal Odliczenia, decimal Podstawa, decimal Podatek)
{
    internal static IReadOnlyList<PozycjaRyczaltuDto> Z(KwotyRyczaltu k) => [.. k.Pozycje.Select(p => new PozycjaRyczaltuDto(p.Stopa, p.Przychod, p.Odliczenia, p.Podstawa, p.Podatek))];
}

public sealed record WersjaRyczaltuDto(int Wersja, DateTimeOffset ZatwierdzonoO, decimal Ryczalt, string? Uzasadnienie);

/// <summary>
/// Ryczałt okresu liczony na bieżąco narastająco od początku roku; <see cref="Status"/>: <c>Robocze</c>, <c>Zatwierdzone</c> albo <c>WymagaKorekty</c>.
/// Odliczenia są pokazane w wysokości wykorzystanej, a <see cref="Pozycje"/> — podział na stopy procentowe.
/// </summary>
public sealed record RyczaltOkresuDto(
    string Okres, string Status, int Wersja, decimal Przychod, decimal Straty, decimal SkladkiSpoleczne, decimal SkladkaZdrowotna, decimal Odliczenia, decimal Podstawa, decimal Podatek,
    decimal Poprzednie, decimal Ryczalt, DateOnly Termin, decimal Zaplacono, decimal DoZaplaty, string? Uzasadnienie, IReadOnlyList<PozycjaRyczaltuDto> Pozycje,
    IReadOnlyList<string> Ostrzezenia, IReadOnlyList<WersjaRyczaltuDto> Wersje)
{
    internal static RyczaltOkresuDto Z(LiczenieRyczaltu.Rozliczenie r)
    {
        var k = r.Kwoty;
        var ostatnia = r.Wersje.Count == 0 ? null : r.Wersje[^1];
        var status = ostatnia is null ? StatusyZaliczekPit.Robocze : ostatnia.Zgodny(k, r.Poprzednie) ? StatusyZaliczekPit.Zatwierdzone : StatusyZaliczekPit.WymagaKorekty;
        return new(
            r.Okres.ToString(), status, ostatnia?.Wersja ?? 0, k.Przychod, k.Straty, k.SkladkiSpoleczne, k.Zdrowotna, k.Odliczenia, k.Podstawa, k.Podatek, r.Poprzednie, r.DoZaplaty,
            r.Termin, r.Zaplacono, r.DoZaplaty - r.Zaplacono, null, PozycjaRyczaltuDto.Z(k), r.Ostrzezenia,
            [.. r.Wersje.Select(w => new WersjaRyczaltuDto(w.Wersja, w.ZatwierdzonoO, w.Kwota, w.Uzasadnienie))]);
    }
}

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record RyczaltRoku(int? Rok) : IQuery<CursorPage<RyczaltOkresuDto>>, ITenantScoped;

public sealed class RyczaltRokuValidator : AbstractValidator<RyczaltRoku>
{
    public RyczaltRokuValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record PobierzRyczalt(string Okres) : IQuery<RyczaltOkresuDto>, ITenantScoped;

internal sealed class RyczaltRokuHandler(LiczenieRyczaltu liczenie, IBusinessCalendar kalendarz) :
    IRequestHandler<RyczaltRoku, Result<CursorPage<RyczaltOkresuDto>>>, IRequestHandler<PobierzRyczalt, Result<RyczaltOkresuDto>>
{
    public async Task<Result<CursorPage<RyczaltOkresuDto>>> Handle(RyczaltRoku request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var r = await liczenie.OkresyAsync(request.Rok ?? dzis.Year, dzis, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            // Pusta lista zamiast błędu, gdy w wybranym roku nie ma czego liczyć; powód podaje rozliczenie roczne.
            return r.Error == LiczenieRyczaltu.PrzedDzialalnoscia || r.Error == LiczenieRyczaltu.InnaForma ? new CursorPage<RyczaltOkresuDto>([], null) : r.Error;
        }

        return new CursorPage<RyczaltOkresuDto>([.. r.Value.Reverse().Select(RyczaltOkresuDto.Z)], null);
    }

    public async Task<Result<RyczaltOkresuDto>> Handle(PobierzRyczalt request, CancellationToken cancellationToken)
    {
        var r = await liczenie.OkresAsync(request.Okres, cancellationToken).ConfigureAwait(false);
        return r.IsFailure ? r.Error : RyczaltOkresuDto.Z(r.Value);
    }
}

/// <summary><paramref name="Ryczalt"/> — kwota widziana przez użytkownika; inna przy zatwierdzaniu oznacza, że dane zmieniły się w międzyczasie.</summary>
public sealed record ZatwierdzenieRyczaltuDane(string? Uzasadnienie, decimal? Ryczalt = null);

/// <summary>Zatwierdza ryczałt zakończonego okresu albo jego korektę (kolejną wersję).</summary>
[RequiresPermission("ryczalt.zatwierdz")]
[AllowApiKey]
public sealed record ZatwierdzRyczalt(string Okres, ZatwierdzenieRyczaltuDane Dane) : ICommand<RyczaltOkresuDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => "ryczalt-okres";

    string IAuditSubject.ResourceId => Okres;
}

public sealed class ZatwierdzRyczaltValidator : AbstractValidator<ZatwierdzRyczalt>
{
    public ZatwierdzRyczaltValidator()
    {
        RuleFor(x => x.Okres).Matches(PitWzorce.OkresZaliczki).WithMessage("Okres w postaci RRRR-MM albo RRRR-Qn.");
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Uzasadnienie).MaximumLength(RyczaltOkresu.MaksymalnaDlugoscUzasadnienia).OverridePropertyName("uzasadnienie").When(x => x.Dane is not null);
    }
}

internal sealed class ZatwierdzRyczaltHandler(IRyczaltRepository ryczalt, LiczenieRyczaltu liczenie, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZatwierdzRyczalt, Result<RyczaltOkresuDto>>
{
    public async Task<Result<RyczaltOkresuDto>> Handle(ZatwierdzRyczalt request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wynik = await liczenie.OkresAsync(request.Okres, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var r = wynik.Value;
        if (r.Okres.Koniec >= kalendarz.Today())
        {
            return Error.BusinessRule("ryczalt.okres_trwa", "Okres jeszcze się nie skończył.");
        }

        if (r.Zawieszenie)
        {
            return LiczenieRyczaltu.OkresZawieszenia;
        }

        if (request.Dane.Ryczalt is { } widziany && widziany != r.DoZaplaty)
        {
            return Error.Conflict("ryczalt.kwota_zmieniona", "Ryczałt zmienił się w międzyczasie — sprawdź go jeszcze raz.");
        }

        var nowy = RyczaltOkresu.Zatwierdz(
            new RyczaltOkresuId(ids.NewId()), tenantId, r.Okres, r.Wersje.Count == 0 ? null : r.Wersje[^1], r.Kwoty, r.Poprzednie, request.Dane.Uzasadnienie, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        ryczalt.Add(nowy.Value);
        return RyczaltOkresuDto.Z(r with { Wersje = [.. r.Wersje, nowy.Value] });
    }
}

/// <summary>Strażnik ustawień firmy: forma opodatkowania i okres wpłat nie zmieniają się w roku z zatwierdzonym ryczałtem albo zamkniętym miesiącem ewidencji.</summary>
internal sealed class RyczaltRozliczonyRokGuard(IRyczaltRepository ryczalt) : IUstawienieFirmyGuard
{
    public async Task<Result> SprawdzAsync(RodzajUstawienia rodzaj, DateOnly obowiazujeOd, CancellationToken cancellationToken)
    {
        if (rodzaj is not (RodzajUstawienia.FormaOpodatkowania or RodzajUstawienia.OkresZaliczekPit))
        {
            return Result.Success();
        }

        return await ryczalt.OstatniRozliczonyRokAsync(cancellationToken).ConfigureAwait(false) >= obowiazujeOd.Year
            ? Error.BusinessRule("ryczalt.ustawienie_rok_rozliczony", "W tym roku jest już zatwierdzony ryczałt albo zamknięty miesiąc ewidencji przychodów — podaj datę od kolejnego roku.")
            : Result.Success();
    }
}

/// <summary>Dane do zeznania PIT-28 w części dotyczącej działalności; dla roku w toku — prognoza.</summary>
public sealed record RozliczenieRoczneRyczaltuDto(
    int Rok, decimal Przychod, decimal Straty, decimal SkladkiSpoleczne, decimal SkladkaZdrowotna, decimal Odliczenia, decimal Podstawa, decimal Podatek, decimal Nalezne, decimal Wplacono,
    decimal DoZaplaty, decimal Nadplata, DateOnly Termin, IReadOnlyList<PozycjaRyczaltuDto> Pozycje, IReadOnlyList<string> Ostrzezenia);

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record RozliczenieRoczneRyczaltu(int? Rok) : IQuery<RozliczenieRoczneRyczaltuDto>, ITenantScoped;

public sealed class RozliczenieRoczneRyczaltuValidator : AbstractValidator<RozliczenieRoczneRyczaltu>
{
    public RozliczenieRoczneRyczaltuValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class RozliczenieRoczneRyczaltuHandler(LiczenieRyczaltu liczenie, IBusinessCalendar kalendarz)
    : IRequestHandler<RozliczenieRoczneRyczaltu, Result<RozliczenieRoczneRyczaltuDto>>
{
    public async Task<Result<RozliczenieRoczneRyczaltuDto>> Handle(RozliczenieRoczneRyczaltu request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var r = await liczenie.RokAsync(rok, dzis, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var w = r.Value;
        var k = w.Kwoty;
        return new RozliczenieRoczneRyczaltuDto(
            rok, k.Przychod, k.Straty, k.SkladkiSpoleczne, k.Zdrowotna, k.Odliczenia, k.Podstawa, k.Podatek, w.Nalezne, w.Wplacono, Math.Max(k.Podatek - w.Wplacono, 0m),
            Math.Max(w.Wplacono - k.Podatek, 0m), w.Termin, PozycjaRyczaltuDto.Z(k), w.Ostrzezenia);
    }
}

/// <summary>Terminy wpłat ryczałtu i zeznania PIT-28.</summary>
internal sealed class ZrodloTerminowRyczaltu(LiczenieRyczaltu liczenie, IBusinessCalendar kalendarz, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "ryczalt";

    public string Nazwa => translator.T("ryczalt.terminy.nazwa");

    public string UprawnienieDoSzczegolow => "ryczalt.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = new List<TerminZrodla>();
        var dzis = kalendarz.Today();
        for (var rok = od.Year - 1; rok <= @do.Year; rok++)
        {
            var okresy = await liczenie.OkresyAsync(rok, @do, cancellationToken).ConfigureAwait(false);
            if (okresy.IsFailure)
            {
                continue;
            }

            wynik.AddRange(okresy.Value.Where(z => !z.Zawieszenie && z.Termin >= od && z.Termin <= @do).Select(z =>
            {
                var pozostalo = Math.Max(z.DoZaplaty - z.Zaplacono, 0m);
                return new TerminZrodla(
                    z.Okres.ToString(), translator.T("ryczalt.terminy.wplata", z.Okres.ToString()), z.Termin, null, "art. 21 ust. 1 i 1a ustawy o ryczałcie",
                    pozostalo == 0m && z.Okres.Koniec < dzis && (z.Wersje.Count > 0 || z.Zaplacono > 0m), z.Okres.Poczatek <= dzis ? pozostalo : null, $"/ryczalt/{z.Okres}");
            }));
            if (rok < @do.Year && await liczenie.TerminZeznaniaAsync(rok, cancellationToken).ConfigureAwait(false) is { } zeznanie && zeznanie >= od && zeznanie <= @do)
            {
                wynik.Add(new TerminZrodla($"zeznanie:{rok}", translator.T("ryczalt.terminy.zeznanie", rok), zeznanie, null, "art. 21 ust. 2 pkt 2 ustawy o ryczałcie", Link: "/ryczalt"));
            }
        }

        return wynik;
    }
}
